using System.Diagnostics;
using System.Text;
using Cutline.Core.Application;
using Cutline.Core.Domain;
using Cutline.MSBuild;

namespace Cutline.Trials;

/// <summary>
/// Builds and tests one combination at a time in a fresh copy. The command is fixed here; an exercise supplies only
/// file contents and the name of its solution.
/// </summary>
public sealed class DotnetTrialRunner : ITrialRunner, IDisposable
{
    private const string Program = "dotnet";
    private const string ErrorMark = ": error ";

    private static readonly TimeSpan VersionLimit = TimeSpan.FromMinutes(1);

    /// <summary>What dotnet, NuGet and the operating system need. Everything else could be a credential.</summary>
    private static readonly HashSet<string> InheritedVariables = new(StringComparer.OrdinalIgnoreCase)
    {
        "ALLUSERSPROFILE", "APPDATA", "COMMONPROGRAMFILES", "COMMONPROGRAMFILES(X86)", "COMMONPROGRAMW6432", "COMSPEC",
        "DOTNET_CLI_HOME", "DOTNET_ROOT", "DOTNET_ROOT(X86)", "DOTNET_ROOT_ARM64", "DOTNET_ROOT_X64", "HOME", "HOMEDRIVE",
        "HOMEPATH", "LANG", "LOCALAPPDATA", "NUGET_PACKAGES", "NUMBER_OF_PROCESSORS", "OS", "PATH", "PATHEXT",
        "PROCESSOR_ARCHITECTURE", "PROGRAMDATA", "PROGRAMFILES", "PROGRAMFILES(X86)", "PROGRAMW6432", "SYSTEMDRIVE",
        "SYSTEMROOT", "TEMP", "TMP", "TMPDIR", "USERPROFILE", "WINDIR", "XDG_CACHE_HOME", "XDG_DATA_HOME",
    };

    /// <summary>A build server would outlive its trial and keep the copy in use. The package audit would use the network.</summary>
    private static readonly Dictionary<string, string> FixedVariables = new()
    {
        ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1",
        ["DOTNET_CLI_UI_LANGUAGE"] = "en",
        ["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0",
        ["DOTNET_NOLOGO"] = "1",
        ["MSBUILDDISABLENODEREUSE"] = "1",
        ["NuGetAudit"] = "false",
        ["UseSharedCompilation"] = "false",
    };

    private readonly TrialFolders _folders;
    private bool _sdkChecked;

    /// <param name="fixtureDirectory">The original, which must not contain the temp folder.</param>
    /// <param name="onDiagnostic">Receives problems that do not change a verdict.</param>
    /// <exception cref="InvalidRequestException">Trial copies would be written into the original.</exception>
    public DotnetTrialRunner(string fixtureDirectory, Action<string> onDiagnostic)
    {
        if (new RepositoryPaths(fixtureDirectory).Contains(Path.GetFullPath(Path.GetTempPath())))
        {
            throw new InvalidRequestException("The temp folder lies inside the fixture. Trials need a folder outside it.");
        }

        _folders = new TrialFolders(onDiagnostic);
    }

    public async Task<TrialEvidence> RunAsync(Exercise exercise, EditSet edits, TimeSpan limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(exercise);
        long started = Stopwatch.GetTimestamp();
        TrialFolder folder = _folders.Create(exercise.Materialize(edits));
        try
        {
            if (!_sdkChecked)
            {
                await CheckSdkAsync(exercise.Sdk, folder, cancellationToken).ConfigureAwait(false);
                _sdkChecked = true;
            }

            (int? exitStatus, string output) = await TestAsync(exercise.Solution, folder, limit, cancellationToken).ConfigureAwait(false);
            IReadOnlyList<ResultFile> files = new TrxReader(folder.Source).ReadAll(folder.Results);
            return new TrialEvidence(exitStatus, files, Stopwatch.GetElapsedTime(started), FirstError(output, folder.Source));
        }
        finally
        {
            _folders.Delete(folder);
        }
    }

    public void Dispose() => _folders.Dispose();

    private static async Task CheckSdkAsync(string sdk, TrialFolder folder, CancellationToken cancellationToken)
    {
        (int exitStatus, string output) = await RunAsync(folder, ["--version"], VersionLimit, cancellationToken).ConfigureAwait(false);
        if (exitStatus != 0 || output.Trim() != sdk)
        {
            throw new EnvironmentFailureException($"The exercise needs .NET SDK {sdk}, and dotnet does not provide it.");
        }
    }

    private static async Task<(int? ExitStatus, string Output)> TestAsync(
        string solution, TrialFolder folder, TimeSpan limit, CancellationToken cancellationToken)
    {
        // A trial that takes too long is a verdict and not a broken environment, so the limit is kept here.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(limit);
        try
        {
            string[] arguments = ["test", solution, "-m:1", "--nologo", "--logger", "trx", "--results-directory", folder.Results];
            return await RunAsync(folder, arguments, Timeout.InfiniteTimeSpan, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, string.Empty);
        }
    }

    private static async Task<(int ExitStatus, string Output)> RunAsync(
        TrialFolder folder, string[] arguments, TimeSpan limit, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(Program, arguments)
        {
            WorkingDirectory = folder.Source,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string name in start.Environment.Keys.Where(name => !InheritedVariables.Contains(name)).ToArray())
        {
            start.Environment.Remove(name);
        }

        foreach ((string name, string value) in FixedVariables)
        {
            start.Environment[name] = value;
        }

        string output = string.Empty;
        ChildProcessResult result = await ChildProcess.RunAsync(
            start,
            limit,
            async (reader, token) => output = await reader.ReadToEndAsync(token).ConfigureAwait(false),
            async (reader, token) => await reader.ReadToEndAsync(token).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        return (result.ExitCode, output);
    }

    /// <summary>Helps the reader find a build error. MSBuild appends the project in brackets, which only repeats the path.</summary>
    private static string? FirstError(string output, string source)
    {
        string? line = output.ReplaceLineEndings("\n").Split('\n')
            .FirstOrDefault(line => line.Contains(ErrorMark, StringComparison.Ordinal));
        return line is null ? null : new RepositoryPaths(source).Redact(line).Split(" [")[0].Trim();
    }
}
