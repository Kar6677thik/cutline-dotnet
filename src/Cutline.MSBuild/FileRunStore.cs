using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cutline.Core.Application;
using Cutline.Core.Domain;

namespace Cutline.MSBuild;

/// <summary>
/// Keeps runs in a per-user cache folder: <c>runs/&lt;solution key&gt;/&lt;run id&gt;/</c> with <c>run.json</c> and the raw
/// result files. A run without <c>run.json</c> was interrupted.
/// </summary>
public sealed class FileRunStore : IRunStore
{
    private const int SchemaVersion = 1;
    private const int RetainedRuns = 20;
    private const int KeyLength = 16;
    private const string RecordName = "run.json";
    private const string CacheVariable = "CUTLINE_CACHE_DIR";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly string _root;

    /// <param name="cacheRoot">Absolute cache folder.</param>
    /// <param name="targetRoot">The folder that must stay untouched; the cache may not lie inside it.</param>
    public FileRunStore(string cacheRoot, string targetRoot)
    {
        if (new RepositoryPaths(targetRoot).Contains(cacheRoot))
        {
            throw new InvalidRequestException($"The cache folder '{cacheRoot}' lies inside the target. Set {CacheVariable} to a folder outside it.");
        }

        _root = Path.Combine(cacheRoot, "runs");
    }

    /// <summary>The folder named by the environment, or the platform's per-user cache location.</summary>
    public static string DefaultCacheRoot()
    {
        string? configured = Environment.GetEnvironmentVariable(CacheVariable);
        if (!string.IsNullOrEmpty(configured))
        {
            return Path.GetFullPath(configured);
        }

        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "cutline");
        }

        // The XDG specification says relative values must be ignored.
        string? shared = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
        return Path.IsPathRooted(shared)
            ? Path.Combine(shared, "cutline")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "cutline");
    }

    public RunHistory ReadHistory(string solutionPath)
    {
        string folder = FolderOf(solutionPath);
        var runs = new List<PastRun>();
        int ignored = 0;
        try
        {
            foreach (string directory in RunDirectories(folder))
            {
                if (ReadRecord(directory) is { } run)
                {
                    runs.Add(run);
                }
                else
                {
                    ignored++;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // An unreadable history is the same as a missing one, but it is counted so that the report shows it.
            ignored++;
        }

        return new RunHistory(runs, ignored);
    }

    public RunLocation Reserve(string solutionPath)
    {
        string runId = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture)
            + "-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(3));
        string directory = Path.Combine(FolderOf(solutionPath), runId);
        string results = Path.Combine(directory, "results");
        Guard(() => Directory.CreateDirectory(results));
        return new RunLocation(runId, directory, results);
    }

    public void Save(RunLocation location, RunReport report)
    {
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(report);
        string content = JsonSerializer.Serialize(
            new
            {
                SchemaVersion,
                location.RunId,
                Outcome = report.Outcome.ToString(),
                report.ExitStatus,
                StartedAt = report.Window.Start,
                FinishedAt = report.Window.Finish,
                Suites = report.Suites.Select(suite => new
                {
                    suite.Project,
                    suite.RunId,
                    StartedAt = suite.Timing?.Start,
                    FinishedAt = suite.Timing?.Finish,
                    FailedTests = suite.Tests.Where(test => test.Outcome == TestOutcome.Failed).Select(test => test.Name),
                }),
            },
            Json);
        Guard(() =>
        {
            // Written under another name first, so that a reader never sees half a record.
            string partial = Path.Combine(location.RunDirectory, RecordName + ".partial");
            File.WriteAllText(partial, content);
            File.Move(partial, Path.Combine(location.RunDirectory, RecordName));

            foreach (string old in RunDirectories(Path.GetDirectoryName(location.RunDirectory)!).SkipLast(RetainedRuns))
            {
                Directory.Delete(old, recursive: true);
            }
        });
    }

    private static PastRun? ReadRecord(string directory)
    {
        string path = Path.Combine(directory, RecordName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            JsonElement record = document.RootElement;
            return record.ValueKind == JsonValueKind.Object
                && record.TryGetProperty("schemaVersion", out JsonElement version)
                && version.ValueKind == JsonValueKind.Number
                && version.TryGetInt32(out int number)
                && number == SchemaVersion
                && record.TryGetProperty("outcome", out JsonElement outcome)
                && outcome.ValueKind == JsonValueKind.String
                && Enum.TryParse(outcome.GetString(), out RunOutcome value)
                    ? new PastRun(Path.GetFileName(directory), value)
                    : null;
        }
        catch (JsonException)
        {
            return null; // Counted by the caller as an ignored record.
        }
    }

    private static IEnumerable<string> RunDirectories(string folder) => Directory.Exists(folder)
        ? Directory.GetDirectories(folder).Order(StringComparer.Ordinal)
        : [];

    // The key hides nothing; it only gives solutions with the same name separate folders.
    private string FolderOf(string solutionPath)
    {
        string path = Path.GetFullPath(solutionPath);
        byte[] identity = Encoding.UTF8.GetBytes(OperatingSystem.IsWindows() ? path.ToUpperInvariant() : path);
        string key = Convert.ToHexStringLower(SHA256.HashData(identity))[..KeyLength];
        return Path.Combine(_root, $"{Path.GetFileNameWithoutExtension(path)}-{key}");
    }

    private void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new EnvironmentFailureException($"The cache folder '{_root}' cannot be written: {exception.Message}", exception);
        }
    }
}
