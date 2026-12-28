using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cutline.Analysis;

namespace Cutline.Experiments;

/// <summary>State of the original exercise, taken by the harness and not by Cutline.</summary>
/// <param name="Entries">Files and folders, git state included.</param>
/// <param name="Before">Digest over paths, contents and write times before the search.</param>
/// <param name="After">The same after it.</param>
internal sealed record TreeState(int Entries, string Before, string After);

/// <summary>One complete search: one line of <c>searches.jsonl</c>.</summary>
/// <param name="Repetition">Independent repetition with its own copy of the exercise.</param>
/// <param name="StartedAt">Wall-clock start.</param>
/// <param name="WallMs">Elapsed time seen from outside the process.</param>
/// <param name="ExitStatus">Exit status of Cutline.</param>
/// <param name="LoadAverage">One-minute load average of the machine just before the search.</param>
/// <param name="Original">Whether the original stayed as it was.</param>
/// <param name="LeftoverFolders">Trial folders in the temp location that were not there before.</param>
/// <param name="Report">Cutline's JSON report, unchanged; null when there was none.</param>
internal sealed record SearchEvent(
    int Repetition,
    DateTimeOffset StartedAt,
    double WallMs,
    int ExitStatus,
    double? LoadAverage,
    TreeState Original,
    int LeftoverFolders,
    JsonElement? Report)
{
    public const string FileName = "searches.jsonl";

    /// <summary>Why the search cannot support a result, or null.</summary>
    public string? Error => this switch
    {
        { Report: null } => "no machine-readable report",
        { ExitStatus: not 0 } => $"exit status {ExitStatus}",
        _ when Original.Before != Original.After => "the original changed",
        { LeftoverFolders: > 0 } => "trial folders were left behind",
        _ => null,
    };
}

/// <summary>Runs <c>cutline whodunit</c> on a committed copy of the bundled exercise and records what it reports.</summary>
internal sealed class WhodunitCapture(string tool, string fixture, string results, int repetition)
{
    public const string Guess = "free-shipping-threshold";

    private const string TrialFolders = "cutline-whodunit-*";

    // A search is about 70 builds, one after another.
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(90);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using FixtureCopy copy = await FixtureCopy.CreateAsync(fixture, cancellationToken).ConfigureAwait(false);
        string[] command = ["dotnet", tool, "whodunit", "--fixture", copy.Target, "--guess", Guess, "--json"];
        HashSet<string> earlier = [.. Folders()];
        double? load = Machine.LoadAverage();
        (int entries, string before) = Digest(copy.Target);

        CommandResult result = await BenchTool.RunAsync(copy.Target, command, copy.Environment, cancellationToken, Limit).ConfigureAwait(false);

        var item = new SearchEvent(
            repetition,
            result.StartedAt,
            Math.Round(result.Elapsed.TotalMilliseconds, 1),
            result.ExitStatus,
            load,
            new TreeState(entries, before, Digest(copy.Target).Digest),
            Folders().Count(folder => !earlier.Contains(folder)),
            result.Output.Length == 0 ? null : JsonDocument.Parse(result.Output).RootElement);
        await File.AppendAllTextAsync(
            Path.Combine(results, SearchEvent.FileName), JsonSerializer.Serialize(item, RawData.Json) + "\n", cancellationToken).ConfigureAwait(false);
        Console.Out.WriteLine($"search {repetition}: {item.WallMs} ms, {item.Error ?? "ok"}");
    }

    private static string[] Folders() => Directory.GetDirectories(Path.GetTempPath(), TrialFolders);

    private static (int Entries, string Digest) Digest(string root)
    {
        string[] lines =
        [
            .. new DirectoryInfo(root).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
                .Select(entry => Describe(root, entry))
                .Order(StringComparer.Ordinal),
        ];
        return (lines.Length, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(lines)))));
    }

    private static string Describe(string root, FileSystemInfo entry)
    {
        // Enumeration on Windows returns the times stored in the parent folder, which NTFS may update late.
        entry.Refresh();
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Path.GetRelativePath(root, entry.FullName)} {entry.LastWriteTimeUtc.Ticks} {(entry is FileInfo ? Provenance.Hash(entry.FullName) : "folder")}\n");
    }
}

/// <summary>Writes the conditions of the searches and a summary that is computed from the raw file alone.</summary>
internal sealed class WhodunitManifest(string source, string results, string command)
{
    private const string Fixture = "fixtures/checkout";

    private static readonly string[] Limitations =
    [
        "One constructed exercise with six edits, two of which were written to interact. It shows that the search works, not how often such pairs occur.",
        "The conclusion covers these edits, this test and this SDK. It proves no cause outside the exercise.",
        "Combinations outside the neighbourhood of the answer ran once per search.",
        "The machine is virtual and shared with other tenants. Their load is part of every time.",
        "Build servers are off, which makes each trial slower than a build on a developer machine.",
        "Memory use was not measured.",
    ];

    public async Task WriteAsync(CancellationToken cancellationToken)
    {
        string raw = Path.Combine(results, SearchEvent.FileName);
        SearchEvent[] searches =
        [
            .. File.ReadLines(raw).Where(line => line.Length > 0)
                .Select(line => JsonSerializer.Deserialize<SearchEvent>(line, RawData.Json)!)
                .OrderBy(search => search.Repetition),
        ];
        SearchEvent[] usable = [.. searches.Where(search => search.Error is null)];
        var provenance = new Provenance(source);
        await Provenance.WriteAsync(
            results,
            new
            {
                SchemaVersion = 1,
                RunId = Path.GetFileName(Path.TrimEndingDirectorySeparator(results)),
                Command = command,
                Commit = await provenance.CommitAsync(cancellationToken).ConfigureAwait(false),
                Tree = new
                {
                    Sha256 = provenance.TreeHash(),
                    Method = Provenance.TreeHashMethod,
                    Inputs = Provenance.HashedInputs,
                },
                searches[0].StartedAt,
                FinishedAt = searches[^1].StartedAt.AddMilliseconds(searches[^1].WallMs),
                Provenance.Hardware,
                Versions = await provenance.VersionsAsync(Fixture, cancellationToken).ConfigureAwait(false),
                Seeds = new { Exercise = usable.FirstOrDefault()?.Report?.GetProperty("seed").GetInt32(), Use = "orders equally large combinations; the same in every repetition" },
                Workload = new
                {
                    Fixture,
                    Repetitions = searches.Length,
                    WhodunitCapture.Guess,
                    Baseline = "none: there is no other tool or order to compare with",
                    Environment = BenchTool.Conditions,
                },
                RawEvents = new { File = SearchEvent.FileName, Count = searches.Length, Sha256 = Provenance.Hash(raw) },
                Summary = new
                {
                    Searches = usable.Select(Summarize),
                    SearchSeconds = Seconds(usable.Select(search => search.WallMs)),
                    TrialSeconds = Seconds(usable.SelectMany(Trials).Select(trial => trial.GetProperty("wallMs").GetDouble())),
                },
                Errors = searches.Where(search => search.Error is not null).Select(search => new { search.Repetition, Reason = search.Error }),
                Exclusions = Array.Empty<object>(),
                Limitations,
            },
            cancellationToken).ConfigureAwait(false);
    }

    private static object Summarize(SearchEvent search)
    {
        JsonElement report = search.Report!.Value;
        return new
        {
            search.Repetition,
            Conclusion = report.GetProperty("conclusion"),
            MinimalSets = report.GetProperty("minimalSets"),
            Combinations = report.GetProperty("combinations"),
            Trials = Trials(search).Count(),
            Rechecks = Trials(search).Count(trial => trial.GetProperty("purpose").GetString() == "recheck"),
            WallSeconds = Math.Round(search.WallMs / 1000, 1),
            OriginalUnchanged = search.Original.Before == search.Original.After,
        };
    }

    private static IEnumerable<JsonElement> Trials(SearchEvent search) => search.Report!.Value.GetProperty("trials").EnumerateArray();

    private static object? Seconds(IEnumerable<double> milliseconds) => Spread.Of(milliseconds) is { } spread
        ? new
        {
            Median = Math.Round(spread.Median / 1000, 1),
            Minimum = Math.Round(spread.Minimum / 1000, 1),
            Maximum = Math.Round(spread.Maximum / 1000, 1),
            spread.Count,
        }
        : null;
}
