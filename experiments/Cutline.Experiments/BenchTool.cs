using System.Diagnostics;
using System.Text;
using Cutline.MSBuild;

namespace Cutline.Experiments;

/// <param name="ExitStatus">Exit status of the command.</param>
/// <param name="Output">What it wrote to stdout.</param>
/// <param name="StartedAt">Wall-clock start.</param>
/// <param name="Elapsed">Time until it ended.</param>
internal sealed record CommandResult(int ExitStatus, string Output, DateTimeOffset StartedAt, TimeSpan Elapsed);

/// <summary>Runs one command of the experiment under fixed conditions, in sequence.</summary>
internal static class BenchTool
{
    private static readonly TimeSpan DefaultLimit = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Build servers that survive a command would make the first run of a series slower than the rest, so they are off
    /// for every command alike. The package audit would contact the network.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Conditions { get; } = new Dictionary<string, string>
    {
        ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1",
        ["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0",
        ["DOTNET_NOLOGO"] = "1",
        ["MSBUILDDISABLENODEREUSE"] = "1",
        ["NuGetAudit"] = "false",
        ["UseSharedCompilation"] = "false",
    };

    public static async Task<CommandResult> RunAsync(
        string directory,
        IReadOnlyList<string> command,
        IReadOnlyDictionary<string, string> environment,
        CancellationToken cancellationToken,
        TimeSpan? limit = null)
    {
        var start = new ProcessStartInfo(command[0], command.Skip(1))
        {
            WorkingDirectory = directory,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach ((string name, string value) in Conditions.Concat(environment))
        {
            start.Environment[name] = value;
        }

        string output = string.Empty;
        DateTimeOffset startedAt = DateTimeOffset.UtcNow;
        long started = Stopwatch.GetTimestamp();
        ChildProcessResult result = await ChildProcess.RunAsync(
            start,
            limit ?? DefaultLimit,
            async (reader, token) => output = await reader.ReadToEndAsync(token).ConfigureAwait(false),
            async (reader, token) => await reader.ReadToEndAsync(token).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        return new CommandResult(result.ExitCode, output, startedAt, Stopwatch.GetElapsedTime(started));
    }

    /// <summary>Runs a command that has to succeed for the experiment to make sense.</summary>
    public static async Task<string> RequireAsync(
        string directory,
        IReadOnlyList<string> command,
        IReadOnlyDictionary<string, string> environment,
        CancellationToken cancellationToken)
    {
        CommandResult result = await RunAsync(directory, command, environment, cancellationToken).ConfigureAwait(false);
        return result.ExitStatus == 0
            ? result.Output
            : throw new InvalidOperationException($"'{string.Join(' ', command)}' ended with {result.ExitStatus}: {result.Output}");
    }
}
