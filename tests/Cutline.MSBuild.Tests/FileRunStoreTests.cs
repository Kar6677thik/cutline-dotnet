using System.Globalization;
using Cutline.Core.Application;
using Cutline.Core.Domain;

namespace Cutline.MSBuild.Tests;

public sealed class FileRunStoreTests : IDisposable
{
    private const int RetainedRuns = 20;

    private static readonly RunReport Report = new(
        ["dotnet", "test"],
        1,
        RunOutcome.TestFailure,
        TimeInterval.Create(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(5))!,
        Completeness.Complete,
        1,
        1,
        [new SuiteRun("tests/A.csproj", null, null, [new ReportedTest("1", "A.One", TestOutcome.Failed, null, null, null)])],
        []);

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("cutline-store-");

    private string Cache => Path.Combine(_directory.FullName, "cache");

    private string Target => Path.Combine(_directory.FullName, "target");

    private string Solution => Path.Combine(Target, "App.slnx");

    public void Dispose() => _directory.Delete(recursive: true);

    [Fact]
    public void First_run_has_no_history_and_reading_creates_nothing()
    {
        RunHistory history = new FileRunStore(Cache, Target).ReadHistory(Solution);

        Assert.Equal((0, 0), (history.Runs.Count, history.IgnoredRecords));
        Assert.False(Directory.Exists(Cache));
    }

    [Fact]
    public void Saved_runs_become_history_of_the_same_solution_only()
    {
        var store = new FileRunStore(Cache, Target);
        RunLocation location = store.Reserve(Solution);
        store.Save(location, Report);

        Assert.True(Directory.Exists(location.ResultsDirectory));
        Assert.Equal(new PastRun(location.RunId, RunOutcome.TestFailure), Assert.Single(store.ReadHistory(Solution).Runs));
        Assert.Empty(store.ReadHistory(Path.Combine(Target, "other", "App.slnx")).Runs);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"schemaVersion":99,"outcome":"Passed"}""")]
    [InlineData("""{"schemaVersion":1,"outcome":"Sideways"}""")]
    public void Interrupted_and_unreadable_records_are_counted_not_fatal(string? record)
    {
        var store = new FileRunStore(Cache, Target);
        RunLocation location = store.Reserve(Solution);
        if (record is not null)
        {
            File.WriteAllText(Path.Combine(location.RunDirectory, "run.json"), record);
        }

        RunHistory history = store.ReadHistory(Solution);

        Assert.Equal((0, 1), (history.Runs.Count, history.IgnoredRecords));
    }

    [Fact]
    public void Only_the_newest_runs_are_kept()
    {
        var store = new FileRunStore(Cache, Target);
        string runs = Path.GetDirectoryName(store.Reserve(Solution).RunDirectory)!;
        for (int index = 0; index < RetainedRuns; index++)
        {
            Directory.CreateDirectory(Path.Combine(runs, "2000-" + index.ToString("00", CultureInfo.InvariantCulture)));
        }

        store.Save(store.Reserve(Solution), Report);

        string[] left = [.. Directory.GetDirectories(runs).Select(path => Path.GetFileName(path)!).Order(StringComparer.Ordinal)];
        Assert.Equal(RetainedRuns, left.Length);
        Assert.Equal("2000-02", left[0]);
    }

    [Fact]
    public void Cache_inside_the_target_is_refused() =>
        Assert.Throws<InvalidRequestException>(() => new FileRunStore(Path.Combine(Target, ".cache"), Target));

    [Fact]
    public void Unusable_cache_folder_is_an_environment_failure()
    {
        File.WriteAllText(Cache, "a file, not a folder");

        Assert.Throws<EnvironmentFailureException>(() => new FileRunStore(Cache, Target).Reserve(Solution));
    }

    [Fact]
    public void Target_is_the_repository_or_the_solution_folder()
    {
        string nested = Path.Combine(Target, "src", "App.slnx");
        Directory.CreateDirectory(Path.GetDirectoryName(nested)!);
        Assert.Equal(Path.GetDirectoryName(nested), TargetFolder.Find(nested));

        File.WriteAllText(Path.Combine(Target, ".git"), "gitdir: elsewhere");
        Assert.Equal(Target, TargetFolder.Find(nested));
    }
}
