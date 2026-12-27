using System.Diagnostics;
using System.Text;

namespace Cutline.MSBuild;

internal sealed record GitResult(int ExitCode, string Output, string Error);

/// <summary>
/// Runs read-only git commands. Optional locks, the file-system monitor and prompts are off so that asking a
/// question cannot write to the repository or wait for input.
/// </summary>
internal sealed class GitClient(TimeSpan timeout)
{
    // The file-system monitor may be a user-configured command.
    private static readonly string[] SafetyOptions = ["-c", "core.fsmonitor=false", "-c", "core.quotePath=false"];

    // Set when Cutline is started from a hook; they would redirect git to another repository or index.
    private static readonly string[] InheritedVariables =
        ["GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_PREFIX", "GIT_OBJECT_DIRECTORY", "GIT_COMMON_DIR"];

    public async Task<GitResult> RunAsync(
        string workingDirectory,
        IEnumerable<string> arguments,
        string? indexFile,
        CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in SafetyOptions.Concat(arguments))
        {
            start.ArgumentList.Add(argument);
        }

        foreach (string variable in InheritedVariables)
        {
            start.Environment.Remove(variable);
        }

        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["LC_ALL"] = "C";
        if (indexFile is not null)
        {
            start.Environment["GIT_INDEX_FILE"] = indexFile;
        }

        string output = string.Empty;
        string error = string.Empty;
        ChildProcessResult result = await ChildProcess.RunAsync(
            start,
            timeout,
            async (reader, token) => output = await reader.ReadToEndAsync(token).ConfigureAwait(false),
            async (reader, token) => error = await reader.ReadToEndAsync(token).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

        // Part of a file list would look like a complete answer.
        return result.OutputComplete
            ? new GitResult(result.ExitCode, output, error)
            : throw new Core.Domain.EnvironmentFailureException("git ended, but its output did not.");
    }
}
