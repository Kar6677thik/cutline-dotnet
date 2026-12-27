using Cutline.Core.Domain;

namespace Cutline.Analysis.Tests;

public sealed class AnalysisTests
{
    private const string Slow = "tests/Slow.csproj";
    private const string Quick = "tests/Quick.csproj";
    private static readonly DateTimeOffset Zero = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Policies_see_earlier_runs_only()
    {
        BenchEvent[] events =
        [
            Run(1, "warm-up", warmUp: true, failing: null),
            Plan(2, "first"),
            Run(3, "first", warmUp: false, failing: Quick),
            Plan(4, "second"),
            Run(5, "second", warmUp: false, failing: Quick),
        ];

        IReadOnlyList<EvaluatedRun> runs = ScheduleEvaluation.Evaluate(events);

        Assert.Equal(["first", "second"], runs.Select(run => run.Source.Scenario));

        // One worker, slow (10 s) declared before quick (2 s), which fails at its end.
        Assert.Equal(Seconds(12), runs[0].Replays[SchedulePolicy.Declared].FirstFailure);
        Assert.Equal(Seconds(2), runs[0].Replays[SchedulePolicy.ShortestFirst].FirstFailure);

        // The failure of the first run is news to it and history to the second.
        Assert.Equal(Seconds(12), runs[0].Replays[SchedulePolicy.RecentFailureFirst].FirstFailure);
        Assert.Contains(SchedulePolicy.RecentFailureFirst, runs[0].WithoutHistory);
        Assert.Equal(Seconds(2), runs[1].Replays[SchedulePolicy.RecentFailureFirst].FirstFailure);
        Assert.Empty(runs[1].WithoutHistory);

        // Live numbers include the second before the first suite; phase numbers do not.
        Assert.Equal((13.0, 12.0), (runs[0].LiveFirstFailure, runs[0].PhaseFirstFailure));
        Assert.Equal((14.0, 12.0), (runs[0].LiveMakespan, runs[0].PhaseMakespan));
        Assert.All(runs, run => Assert.Equal(Seconds(12), run.ExistingReplay.Makespan));
    }

    [Fact]
    public void Unusable_events_are_excluded_and_named()
    {
        BenchEvent good = Run(2, "edit", warmUp: false, failing: Quick);
        BenchEvent[] bad =
        [
            good with { ExitStatus = 3 },
            good with { Run = null },
            good with { Run = good.Run! with { Completeness = "incomplete" } },
            good with { Run = good.Run! with { Suites = [good.Run!.Suites[0] with { StartedAt = null }] } },
        ];

        Assert.Null(good.Error);
        Assert.All(bad, item =>
        {
            Assert.NotNull(item.Error);
            Assert.Empty(ScheduleEvaluation.Evaluate([Plan(1, "edit"), item]));
            Assert.Contains(item.Error, ReportWriter.Write("x", [Plan(1, "edit"), item]), StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Events_survive_a_round_trip()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("cutline-analysis-");
        try
        {
            RawData.Append(directory.FullName, Run(2, "edit", warmUp: false, failing: Quick));
            RawData.Append(directory.FullName, Plan(1, "edit"));

            IReadOnlyList<BenchEvent> events = RawData.Read(directory.FullName);

            Assert.Equal([1, 2], events.Select(item => item.Sequence));
            Assert.Null(events[0].Plan!.Distances[Slow]);
            Assert.Single(ScheduleEvaluation.Evaluate(events));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(new[] { 3.0, 1.0, 2.0 }, "2.00 [1.00, 3.00]")]
    [InlineData(new[] { 4.0, 1.0 }, "2.50 [1.00, 4.00]")]
    public void Spread_is_median_and_range(double[] values, string expected) =>
        Assert.Equal(expected, Spread.Of(values)!.ToString());

    /// <summary>Numbers in the repository must follow from the raw data next to them.</summary>
    [Fact]
    public void Committed_reports_match_their_raw_data()
    {
        string results = Path.Combine(SourceRoot(), "results");
        string[] directories = !Directory.Exists(results) ? [] :
            [.. Directory.GetDirectories(results).Where(directory => File.Exists(Path.Combine(directory, RawData.EventsFile)))];
        Assert.All(directories, directory => Assert.Equal(
            File.ReadAllText(Path.Combine(directory, "report.md")),
            ReportWriter.Write(Path.GetFileName(directory), RawData.Read(directory))));
    }

    private static TimeSpan Seconds(double value) => TimeSpan.FromSeconds(value);

    private static BenchEvent Plan(int sequence, string scenario) => new(
        1, sequence, scenario, 1, EventKind.Plan, false, Zero, 100, 0, 0, null,
        Plan: new PlanFacts("evidence", [Slow, Quick], new Dictionary<string, int?> { [Slow] = null, [Quick] = 1 }));

    private static BenchEvent Run(int sequence, string scenario, bool warmUp, string? failing)
    {
        SuiteTiming Suite(string project, double start, double finish) => new(
            project, Guid.NewGuid(), Zero.AddSeconds(start), Zero.AddSeconds(finish),
            [new TestFacts("id", "name", project == failing ? "failed" : "passed", 1, Zero.AddSeconds(start), Zero.AddSeconds(finish))]);

        int exitStatus = failing is null ? 0 : 1;
        return new BenchEvent(
            1, sequence, scenario, 1, EventKind.Cutline, warmUp, Zero, 15_000, exitStatus, exitStatus, 0.5,
            new RunFacts("any", "complete", Zero, Zero.AddSeconds(14), 100, [], [Suite(Slow, 1, 11), Suite(Quick, 11, 13)]));
    }

    private static string SourceRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Cutline.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Tests must run from inside the source tree.");
    }
}
