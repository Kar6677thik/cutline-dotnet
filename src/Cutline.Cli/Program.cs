using System.Text;
using Cutline.Cli;
using Cutline.Core.Application;
using Cutline.Core.Domain;
using Cutline.MSBuild;
using Cutline.Trials;

const int Success = 0;
const int NoGlobalMinimum = 1;
const int InvalidRequest = 2;
const int EnvironmentFailure = 3;
const int Cancelled = 130;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, signal) =>
{
    signal.Cancel = true;
    cancellation.Cancel();
};

try
{
    (string output, int exitCode) = await RunAsync(CommandLine.Parse(args), cancellation.Token).ConfigureAwait(false);
    if (Console.IsOutputRedirected)
    {
        // Windows would encode for the console's code page, which breaks JSON and paths with non-ASCII characters.
        using Stream redirected = Console.OpenStandardOutput();
        redirected.Write(Encoding.UTF8.GetBytes(output));
    }
    else
    {
        Console.Out.Write(output);
    }

    return exitCode;
}
catch (InvalidRequestException exception)
{
    Console.Error.WriteLine($"cutline: {exception.Message}");
    Console.Error.WriteLine("Run 'cutline --help' for usage.");
    return InvalidRequest;
}
catch (EnvironmentFailureException exception)
{
    Console.Error.WriteLine($"cutline: {exception.Message}");
    return EnvironmentFailure;
}
catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
{
    Console.Error.WriteLine("cutline: cancelled.");
    return Cancelled;
}

static async Task<(string Output, int ExitCode)> RunAsync(Command command, CancellationToken cancellationToken)
{
    // Windows treats two spellings of a path as one file; Linux does not.
    StringComparer paths = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    var workspaces = new MsBuildWorkspaceReader(paths);
    var planTests = new PlanTests(new GitChangeSource(), workspaces, new TestPlanner(paths));

    switch (command)
    {
        case PlanCommand plan:
            TestPlan result = await planTests.ExecuteAsync(plan.Request, cancellationToken).ConfigureAwait(false);
            return (
                plan.Format == OutputFormat.Json ? JsonPlanFormatter.Format(result) : Text(plan.Format).FormatPlan(result),
                Success);
        case WhyCommand why:
            ProjectExplanation explanation = await new ExplainProject(planTests, paths)
                .ExecuteAsync(why.Request, why.Project, cancellationToken)
                .ConfigureAwait(false);
            return (new TextFormatter(useColor: false).FormatExplanation(explanation), Success);
        case RunCommand run:
            string target = TargetFolder.Find(run.SolutionPath);
            RecordedRun recorded = await new RunTests(
                    new DotnetTestRunner(Console.Error.WriteLine),
                    workspaces,
                    new FileRunStore(FileRunStore.DefaultCacheRoot(), target),
                    new RunEvaluator(paths),
                    TimeProvider.System)
                .ExecuteAsync(new RunRequest(run.SolutionPath, target, run.Arguments, run.Timeout), cancellationToken)
                .ConfigureAwait(false);
            return (
                run.Format == OutputFormat.Json ? JsonRunFormatter.Format(recorded) : Text(run.Format).FormatRun(recorded),
                recorded.Report.ExitStatus);
        case WhodunitCommand whodunit:
            using (var runner = new DotnetTrialRunner(whodunit.Request.FixtureDirectory, ReportProblem))
            {
                bool interactive = !Console.IsInputRedirected && !Console.IsErrorRedirected && whodunit.Format != OutputFormat.Json;
                WhodunitReport solved = await new SolveExercise(
                        new ExerciseReader(),
                        new GuessSource(whodunit.Guess, interactive, Console.In, Console.Error),
                        runner,
                        (exercise, trial) => Console.Error.WriteLine(TextFormatter.FormatProgress(exercise, trial)),
                        TimeProvider.System)
                    .ExecuteAsync(whodunit.Request, cancellationToken)
                    .ConfigureAwait(false);
                return (
                    whodunit.Format == OutputFormat.Json ? JsonWhodunitFormatter.Format(solved) : Text(whodunit.Format).FormatWhodunit(solved),
                    ExitCodeOf(solved));
            }

        default:
            return (CommandLine.Usage, Success);
    }
}

static int ExitCodeOf(WhodunitReport report) => report.Conclusion.Kind switch
{
    ConclusionKind.Cancelled => Cancelled,
    ConclusionKind.GlobalMinimum when report.OriginalUnchanged => Success,
    _ => NoGlobalMinimum,
};

static void ReportProblem(string message) => Console.Error.WriteLine($"cutline: {message}");

static TextFormatter Text(OutputFormat format) => new(useColor: format == OutputFormat.Default
    && !Console.IsOutputRedirected
    && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR")));
