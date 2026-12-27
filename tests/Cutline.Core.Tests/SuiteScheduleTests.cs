using Cutline.Core.Domain;

namespace Cutline.Core.Tests;

public sealed class SuiteScheduleTests
{
    private static readonly SuiteFacts[] Facts =
    [
        new("slow-near", 0, 1, null, Seconds(9)),
        new("quick-far", 1, 3, 2, Seconds(1)),
        new("new", 2, null, null, null),
        new("just-failed", 3, 2, 0, Seconds(5)),
    ];

    [Theory]
    [InlineData(SchedulePolicy.Declared, "slow-near quick-far new just-failed")]
    [InlineData(SchedulePolicy.RecentFailureFirst, "just-failed quick-far slow-near new")]
    [InlineData(SchedulePolicy.ShortestFirst, "quick-far just-failed slow-near new")]
    [InlineData(SchedulePolicy.ReferenceDistanceFirst, "slow-near just-failed quick-far new")]
    public void Each_policy_uses_its_own_fact_and_puts_unknowns_last(SchedulePolicy policy, string expected) =>
        Assert.Equal(expected.Split(' '), SuiteSchedule.Order(policy, Facts.Reverse()));

    [Fact]
    public void Without_facts_every_policy_is_the_declared_order()
    {
        SuiteFacts[] unknown = [new("b", 0, null, null, null), new("a", 1, null, null, null)];

        Assert.All(Enum.GetValues<SchedulePolicy>(), policy => Assert.Equal(["b", "a"], SuiteSchedule.Order(policy, unknown)));
    }

    [Fact]
    public void Replay_matches_a_hand_computed_schedule()
    {
        ObservedSuite[] suites =
        [
            new("a", Seconds(5), null, 0),
            new("b", Seconds(2), null, 0),
            new("c", Seconds(4), Seconds(3), 2),
            new("d", Seconds(1), Seconds(0.5), 1),
        ];

        // Two workers: a 0-5, b 0-2, c 2-6 (fails at 5), d 5-6 (fails at 5.5).
        Assert.Equal(new ReplayResult(Seconds(6), Seconds(5), 3), SuiteSchedule.Replay(suites, 2));

        // One worker: a 0-5, b 5-7, c 7-11 (fails at 10), d 11-12.
        Assert.Equal(new ReplayResult(Seconds(12), Seconds(10), 3), SuiteSchedule.Replay(suites, 1));
    }

    [Fact]
    public void All_clear_is_the_end_of_the_run()
    {
        ReplayResult result = SuiteSchedule.Replay([new("a", Seconds(5), null, 0)], 3);

        Assert.Null(result.FirstFailure);
        Assert.Equal(Seconds(5), result.FirstFailureOrAllClear);
        Assert.Equal(TimeSpan.Zero, SuiteSchedule.Replay([], 1).Makespan);
    }

    [Fact]
    public void A_budget_below_one_worker_is_refused() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => SuiteSchedule.Replay([], 0));

    [Fact]
    public void Replay_keeps_its_bounds_for_random_suites()
    {
        var random = new Random(20261226);
        for (int round = 0; round < 500; round++)
        {
            ObservedSuite[] suites =
            [
                .. Enumerable.Range(0, random.Next(1, 9)).Select(index =>
                {
                    double duration = random.Next(1, 100);
                    bool fails = random.Next(3) == 0;
                    return new ObservedSuite($"s{index}", Seconds(duration), fails ? Seconds(duration * random.NextDouble()) : null, fails ? 1 : 0);
                }),
            ];
            int workers = random.Next(1, 5);
            ObservedSuite[] shuffled = [.. suites];
            random.Shuffle(shuffled);

            ReplayResult result = SuiteSchedule.Replay(shuffled, workers);

            TimeSpan work = Total(suites);
            TimeSpan longest = suites.Max(suite => suite.Duration);
            Assert.InRange(result.Makespan, Max(longest, work / workers), work);
            Assert.Equal(suites.Sum(suite => suite.Failures), result.Failures);
            Assert.Equal(suites.Any(suite => suite.Failures > 0), result.FirstFailure is not null);
            Assert.InRange(result.FirstFailureOrAllClear, TimeSpan.Zero, result.Makespan);
            if (workers == 1)
            {
                Assert.Equal(work, result.Makespan);
            }

            // With a worker for every suite no order can matter.
            Assert.Equal(SuiteSchedule.Replay(suites, suites.Length), SuiteSchedule.Replay(shuffled, suites.Length));
        }
    }

    private static TimeSpan Seconds(double value) => TimeSpan.FromSeconds(value);

    private static TimeSpan Total(IEnumerable<ObservedSuite> suites) =>
        suites.Aggregate(TimeSpan.Zero, (sum, suite) => sum + suite.Duration);

    private static TimeSpan Max(TimeSpan left, TimeSpan right) => left > right ? left : right;
}
