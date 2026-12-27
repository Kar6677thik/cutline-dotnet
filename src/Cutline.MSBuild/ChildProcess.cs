using System.ComponentModel;
using System.Diagnostics;
using Cutline.Core.Domain;

namespace Cutline.MSBuild;

/// <param name="ExitCode">Exit status of the process.</param>
/// <param name="OutputComplete">False when something the process left behind kept its output open.</param>
internal sealed record ChildProcessResult(int ExitCode, bool OutputComplete);

/// <summary>Starts a process that cannot outlive its time limit or a cancellation, and never waits for input.</summary>
internal static class ChildProcess
{
    // Build servers may inherit the output pipes and keep them open after the command itself has finished.
    private static readonly TimeSpan CleanupLimit = TimeSpan.FromSeconds(5);

    public static async Task<ChildProcessResult> RunAsync(
        ProcessStartInfo start,
        TimeSpan timeout,
        Func<StreamReader, CancellationToken, Task> readOutput,
        Func<StreamReader, CancellationToken, Task> readError,
        CancellationToken cancellationToken)
    {
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.UseShellExecute = false;
        start.CreateNoWindow = true;

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            throw new EnvironmentFailureException(
                $"{start.FileName} could not be started. Is it installed and on PATH?", exception);
        }

        process.StandardInput.Close();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            Task reading = Task.WhenAll(
                readOutput(process.StandardOutput, limit.Token),
                readError(process.StandardError, limit.Token));
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            Task first = await Task.WhenAny(reading, Task.Delay(CleanupLimit, limit.Token)).ConfigureAwait(false);
            if (first != reading)
            {
                limit.Token.ThrowIfCancellationRequested();
                return new ChildProcessResult(process.ExitCode, OutputComplete: false);
            }

            await reading.ConfigureAwait(false);
            return new ChildProcessResult(process.ExitCode, OutputComplete: true);
        }
        catch (OperationCanceledException exception)
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(CleanupLimit);
            cancellationToken.ThrowIfCancellationRequested();
            throw new EnvironmentFailureException(
                $"{start.FileName} did not finish within {timeout.TotalSeconds:0} seconds and was stopped.", exception);
        }
    }
}
