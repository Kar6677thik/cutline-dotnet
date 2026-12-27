using Cutline.Core.Domain;

namespace Cutline.Core.Application;

/// <param name="SolutionPath">Absolute path of the solution file.</param>
/// <param name="TargetRoot">Absolute folder that report paths are relative to.</param>
/// <param name="Arguments">Extra <c>dotnet test</c> arguments, already checked by the caller.</param>
/// <param name="Timeout">Limit for the whole command.</param>
public sealed record RunRequest(string SolutionPath, string TargetRoot, IReadOnlyList<string> Arguments, TimeSpan Timeout);

/// <param name="RunId">Name of the run in the cache.</param>
/// <param name="ResultsDirectory">Folder with the raw result files.</param>
/// <param name="Report">What happened.</param>
/// <param name="History">Runs recorded before this one.</param>
/// <param name="DiagnosticTime">Time Cutline spent around the command. Excludes process start and output.</param>
public sealed record RecordedRun(
    string RunId,
    string ResultsDirectory,
    RunReport Report,
    RunHistory History,
    TimeSpan DiagnosticTime);

/// <summary>
/// Runs the solution's own test command once and reports the evidence. It selects, filters and reorders nothing.
/// </summary>
public sealed class RunTests(
    ITestRunner runner,
    IWorkspaceReader workspaces,
    IRunStore store,
    RunEvaluator evaluator,
    TimeProvider clock)
{
    public async Task<RecordedRun> ExecuteAsync(RunRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        long before = clock.GetTimestamp();
        RunHistory history = store.ReadHistory(request.SolutionPath);
        RunLocation location = store.Reserve(request.SolutionPath);
        TimeSpan diagnosticTime = clock.GetElapsedTime(before);

        RunEvidence evidence = await runner
            .RunAsync(request, location.ResultsDirectory, cancellationToken)
            .ConfigureAwait(false);

        // Evaluated afterwards so that it cannot delay the tests, and because the command may have restored packages.
        long after = clock.GetTimestamp();
        DeclaredTestProjects declared = await ReadDeclaredAsync(request, cancellationToken).ConfigureAwait(false);
        RunReport report = Save(location, evaluator.Evaluate(evidence, declared));
        diagnosticTime += clock.GetElapsedTime(after);

        return new RecordedRun(location.RunId, location.ResultsDirectory, report, history, diagnosticTime);
    }

    private async Task<DeclaredTestProjects> ReadDeclaredAsync(RunRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return DeclaredTestProjects.From(await workspaces
                .ReadAsync(request.SolutionPath, request.TargetRoot, cancellationToken)
                .ConfigureAwait(false));
        }
        catch (EnvironmentFailureException exception)
        {
            // The tests have run. Losing the cross-check must not lose their results.
            return new DeclaredTestProjects([], exception.Message);
        }
    }

    private RunReport Save(RunLocation location, RunReport report)
    {
        try
        {
            store.Save(location, report);
            return report;
        }
        catch (EnvironmentFailureException exception)
        {
            var issue = new RunIssue(RunIssueCode.HistoryNotSaved, "cache", exception.Message);
            return report with { Issues = [.. report.Issues, issue] };
        }
    }
}
