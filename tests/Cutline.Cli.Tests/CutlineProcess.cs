using System.Diagnostics;
using System.Text;

namespace Cutline.Cli.Tests;

internal sealed record ProcessResult(int ExitCode, string Output, string Error);

/// <summary>Runs the built executable, so these tests cover the wiring a user gets.</summary>
internal static class CutlineProcess
{
    public static Task<ProcessResult> RunAsync(params string[] arguments) =>
        DotnetAsync(null, [Path.Combine(AppContext.BaseDirectory, "cutline.dll"), .. arguments]);

    public static Task<ProcessResult> RunWithCacheAsync(string cache, params string[] arguments) =>
        DotnetAsync(cache, [Path.Combine(AppContext.BaseDirectory, "cutline.dll"), .. arguments]);

    public static async Task<ProcessResult> DotnetAsync(string? cache, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet", arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        start.Environment["NuGetAudit"] = "false"; // The audit would contact the network.
        if (cache is not null)
        {
            start.Environment["CUTLINE_CACHE_DIR"] = cache;
        }

        using Process process = Process.Start(start)!;
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> error = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);
        return new ProcessResult(process.ExitCode, await output, await error);
    }
}
