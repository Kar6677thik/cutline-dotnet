using Cutline.Core.Application;
using Cutline.Core.Domain;
using static Cutline.Core.Tests.Mysteries;

namespace Cutline.Core.Tests;

public sealed class SolveExerciseTests
{
    private const int Seed = 20261227;
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);
    private readonly FakeExercises _exercises = new();

    [Fact]
    public async Task Six_groups_need_one_run_each_and_rechecks_only_around_the_answer()
    {
        _exercises.Exercise = Mystery(groupCount: 6);
        var runner = new FakeRunner((edits, _) => edits.Contains(1) && edits.Contains(4) ? Verdict.SameFailure : Verdict.Pass);

        WhodunitReport report = await SolveAsync(runner, guess: Set(1, 4));

        Assert.Equal(ConclusionKind.GlobalMinimum, report.Conclusion.Kind);
        Assert.Equal(Set(1, 4), Assert.Single(report.Conclusion.MinimalSets).Edits);
        Assert.Equal(64, report.Verdicts.Count);
        Assert.Equal(71, report.Trials.Count);
        Assert.Equal(Enumerable.Range(1, 71), report.Trials.Select(trial => trial.Sequence));
        Assert.Equal([Set(1), Set(4), Set(1, 4)], report.Verdicts.Where(item => item.Runs == 3).Select(item => item.Edits));
        Assert.Equal((true, true), (report.GuessIsCorrect, report.OriginalUnchanged));
        Assert.All(runner.Limits, limit => Assert.Equal(Limit, limit));

        // The baseline, everything twice, then by size.
        Assert.Equal([EditSet.Empty, EditSet.Full(6), EditSet.Full(6)], runner.Runs.Take(3));
        int[] sizes = [.. report.Trials.Where(trial => trial.Purpose == TrialPurpose.Search).Select(trial => trial.Edits.Count)];
        Assert.Equal(sizes.Order(), sizes);
    }

    [Fact]
    public async Task Seed_decides_the_order_of_equally_large_sets()
    {
        async Task<IReadOnlyList<EditSet>> OrderAsync(int seed)
        {
            _exercises.Exercise = Mystery(groupCount: 6, seed);
            var runner = new FakeRunner((edits, _) => edits.Count == 6 ? Verdict.SameFailure : Verdict.Pass);
            await SolveAsync(runner);
            return runner.Runs;
        }

        IReadOnlyList<EditSet> first = await OrderAsync(1);

        Assert.Equal(first, await OrderAsync(1));
        Assert.NotEqual(first, await OrderAsync(2));
    }

    [Theory]
    [InlineData(Verdict.SameFailure, 1)]
    [InlineData(Verdict.Unresolved, 1)]
    public async Task Search_does_not_start_when_the_baseline_does_not_pass(Verdict baseline, int trials)
    {
        WhodunitReport report = await SolveAsync(new FakeRunner((edits, _) => edits == EditSet.Empty ? baseline : Verdict.SameFailure));

        Assert.Equal((ConclusionKind.NotReproduced, trials), (report.Conclusion.Kind, report.Trials.Count));
        Assert.Empty(report.Conclusion.MinimalSets);
    }

    [Fact]
    public async Task Search_does_not_start_when_the_full_set_fails_only_once()
    {
        WhodunitReport report = await SolveAsync(new FakeRunner((edits, run) => edits.Count == 2 && run == 1 ? Verdict.SameFailure : Verdict.Pass));

        Assert.Equal((ConclusionKind.NotReproduced, 3), (report.Conclusion.Kind, report.Trials.Count));
        Assert.Equal(UnresolvedReason.ConflictingResults, report.Verdicts[^1].Reason);
    }

    [Fact]
    public async Task Flaky_candidate_is_dropped_and_its_supersets_are_examined()
    {
        _exercises.Exercise = Mystery(groupCount: 3);

        // {0} fails once and then passes. {0, 1} fails always.
        var runner = new FakeRunner((edits, run) =>
            edits == Set(0) ? (run == 1 ? Verdict.SameFailure : Verdict.Pass)
            : edits.Contains(0) && edits.Contains(1) ? Verdict.SameFailure : Verdict.Pass);

        WhodunitReport report = await SolveAsync(runner, guess: Set(0));

        Assert.Equal(ConclusionKind.Inconclusive, report.Conclusion.Kind);
        MinimalSet answer = Assert.Single(report.Conclusion.MinimalSets);
        Assert.Equal((Set(0, 1), false), (answer.Edits, answer.Confirmed));
        Assert.Equal([Set(0)], answer.UnresolvedNeighbours);
        Assert.Equal(3, report.Verdicts.Single(item => item.Edits == Set(0, 1)).Runs);
        Assert.Null(report.GuessIsCorrect);
    }

    [Fact]
    public async Task Broken_subset_blocks_the_claim_and_is_named()
    {
        _exercises.Exercise = Mystery(groupCount: 4);
        var runner = new FakeRunner((edits, _) => edits == Set(3) ? Verdict.Unresolved
            : edits.Contains(0) && edits.Contains(1) ? Verdict.SameFailure : Verdict.Pass);

        WhodunitReport report = await SolveAsync(runner);

        Assert.Equal(ConclusionKind.LocalMinimum, report.Conclusion.Kind);
        Assert.Equal([Set(3)], report.Conclusion.UnresolvedSmaller);
    }

    [Fact]
    public async Task Cancellation_keeps_finished_verdicts_and_claims_nothing()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        _exercises.Exercise = Mystery(groupCount: 3);
        int runs = 0;
        var runner = new FakeRunner((edits, _) =>
        {
            if (++runs == 5)
            {
                cancellation.Cancel();
                cancellation.Token.ThrowIfCancellationRequested();
            }

            return edits.Contains(0) ? Verdict.SameFailure : Verdict.Pass;
        });

        WhodunitReport report = await SolveAsync(runner, cancellationToken: cancellation.Token);

        Assert.Equal(ConclusionKind.Cancelled, report.Conclusion.Kind);
        Assert.Empty(report.Conclusion.MinimalSets);
        Assert.Equal((4, 3), (report.Trials.Count, report.Verdicts.Count));
        Assert.True(report.OriginalUnchanged);
    }

    [Fact]
    public async Task Cancellation_while_guessing_runs_nothing()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var runner = new FakeRunner((_, _) => Verdict.Pass);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SolveAsync(runner, cancellationToken: cancellation.Token));

        Assert.Empty(runner.Runs);
    }

    [Fact]
    public async Task Unusable_environment_is_not_a_verdict()
    {
        var runner = new FakeRunner((_, _) => throw new EnvironmentFailureException("no SDK"));

        await Assert.ThrowsAsync<EnvironmentFailureException>(() => SolveAsync(runner));
    }

    [Fact]
    public async Task Change_of_the_original_is_reported()
    {
        var runner = new FakeRunner((edits, _) =>
        {
            _exercises.State = "edited";
            return edits.Count == 2 ? Verdict.SameFailure : Verdict.Pass;
        });

        Assert.False((await SolveAsync(runner)).OriginalUnchanged);
    }

    [Fact]
    public async Task Wrong_guess_is_wrong()
    {
        WhodunitReport report = await SolveAsync(new FakeRunner((edits, _) => edits.Contains(0) ? Verdict.SameFailure : Verdict.Pass), guess: Set(0, 1));

        Assert.False(report.GuessIsCorrect);
    }

    /// <summary>Flaky verdicts everywhere: whatever is confirmed must have shown one verdict in every run.</summary>
    [Fact]
    public async Task Random_flakiness_never_yields_a_confirmed_set_with_disagreeing_runs()
    {
        var random = new Random(Seed);
        for (int round = 0; round < 200; round++)
        {
            int groupCount = random.Next(1, 7);
            _exercises.Exercise = Mystery(groupCount, seed: round);
            int flakyOneIn = random.Next(3, 40);
            Dictionary<EditSet, Verdict> usual = EditSet.All(groupCount).ToDictionary(
                edits => edits,
                edits => edits.Count == groupCount || (edits.Count > 0 && random.Next(6) == 0) ? Verdict.SameFailure : Verdict.Pass);
            var runner = new FakeRunner((edits, _) => random.Next(flakyOneIn) == 0 ? (Verdict)random.Next(3) : usual[edits]);

            WhodunitReport report = await SolveAsync(runner);

            Assert.InRange(report.Trials.Count, 1, 193);
            foreach (MinimalSet answer in report.Conclusion.MinimalSets.Where(answer => answer.Confirmed))
            {
                AssertAlways(report, answer.Edits, Verdict.SameFailure);
                Assert.All(answer.Edits.DirectSubsets, edits => AssertAlways(report, edits, Verdict.Pass));
            }

            if (report.Conclusion.Kind == ConclusionKind.GlobalMinimum)
            {
                int size = report.Conclusion.MinimalSets.First(answer => answer.Confirmed).Edits.Count;
                Assert.All(report.Trials.Where(trial => trial.Edits.Count < size), trial => Assert.Equal(Verdict.Pass, trial.Result.Verdict));
            }
        }
    }

    private static void AssertAlways(WhodunitReport report, EditSet edits, Verdict verdict)
    {
        Verdict[] shown = [.. report.Trials.Where(trial => trial.Edits == edits).Select(trial => trial.Result.Verdict)];
        Assert.InRange(shown.Length, 3, 4);
        Assert.All(shown, item => Assert.Equal(verdict, item));
    }

    private async Task<WhodunitReport> SolveAsync(ITrialRunner runner, EditSet? guess = null, CancellationToken? cancellationToken = null)
    {
        var progress = new List<TrialRecord>();
        WhodunitReport report = await new SolveExercise(
                _exercises, new FakeGuess(guess), runner, (_, trial) => progress.Add(trial), TimeProvider.System)
            .ExecuteAsync(new WhodunitRequest("/fixture", Limit), cancellationToken ?? TestContext.Current.CancellationToken);
        Assert.Equal(report.Trials, progress);
        return report;
    }

    private sealed class FakeExercises : IExerciseSource
    {
        public Exercise Exercise { get; set; } = Mystery(groupCount: 2);

        public string State { get; set; } = "original";

        public Exercise Read(string fixtureDirectory) => Exercise;

        public string Fingerprint(string fixtureDirectory) => State;
    }

    private sealed class FakeGuess(EditSet? guess) : IGuessSource
    {
        public Task<EditSet?> AskAsync(Exercise exercise, CancellationToken cancellationToken) => Task.FromResult(guess);
    }

    /// <summary>Answers from a function of the combination and how often it ran.</summary>
    private sealed class FakeRunner(Func<EditSet, int, Verdict> answer) : ITrialRunner
    {
        private readonly List<EditSet> _runs = [];

        public IReadOnlyList<EditSet> Runs => _runs;

        public List<TimeSpan> Limits { get; } = [];

        public Task<TrialEvidence> RunAsync(Exercise exercise, EditSet edits, TimeSpan limit, CancellationToken cancellationToken)
        {
            _runs.Add(edits);
            Limits.Add(limit);
            return Task.FromResult(EvidenceFor(answer(edits, _runs.Count(run => run == edits))));
        }
    }
}
