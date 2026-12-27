using System.Diagnostics;
using System.Text;
using Cutline.Core.Application;
using Cutline.Core.Domain;

namespace Cutline.MSBuild;

/// <summary>
/// Runs <c>dotnet test</c> on the solution as the user would, and only adds a TRX logger and a private results
/// folder. MSBuild keeps deciding order and concurrency.
/// </summary>
/// <param name="onOutput">Receives each line the command prints, as it is printed. May be called concurrently.</param>
public sealed class DotnetTestRunner(Action<string> onOutput) : ITestRunner
{
    private const string Program = "dotnet";

    public async Task<RunEvidence> RunAsync(
        RunRequest request,
        string resultsDirectory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        string[] arguments =
        [
            "test", Path.GetFileName(request.SolutionPath), .. request.Arguments,
            "--logger", "trx", "--results-directory", resultsDirectory,
        ];
        var start = new ProcessStartInfo(Program, arguments)
        {
            WorkingDirectory = Path.GetDirectoryName(request.SolutionPath)!,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        DateTimeOffset started = DateTimeOffset.UtcNow;
        ChildProcessResult result = await ChildProcess
            .RunAsync(start, request.Timeout, ForwardAsync, ForwardAsync, cancellationToken)
            .ConfigureAwait(false);
        TimeInterval window = TimeInterval.Create(started, DateTimeOffset.UtcNow)
            ?? throw new EnvironmentFailureException("The system clock moved backwards during the run.");

        return new RunEvidence(
            [Program, .. arguments],
            result.ExitCode,
            window,
            new TrxReader(request.TargetRoot).ReadAll(resultsDirectory));
    }

    private async Task ForwardAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            onOutput(line);
        }
    }
}
