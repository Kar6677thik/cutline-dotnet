using Cutline.Core.Domain;
using static Cutline.Core.Tests.Mysteries;

namespace Cutline.Core.Tests;

public sealed class VerdictTableTests
{
    private const int Seed = 20261227;

    [Fact]
    public void Pair_with_passing_parts_is_the_global_minimum()
    {
        Conclusion conclusion = Conclude(3, edits => edits.Contains(0) && edits.Contains(2) ? Fail : Pass);

        Assert.Equal(ConclusionKind.GlobalMinimum, conclusion.Kind);
        MinimalSet answer = Assert.Single(conclusion.MinimalSets);
        Assert.Equal((Set(0, 2), true), (answer.Edits, answer.Confirmed));
        Assert.Empty(conclusion.UnresolvedSmaller);
        Assert.Empty(conclusion.UnresolvedAlternatives);
    }

    [Fact]
    public void Ties_and_larger_minimal_sets_are_all_reported()
    {
        Conclusion conclusion = Conclude(5, edits =>
            edits.Contains(0) || edits.Contains(3) || (edits.Contains(1) && edits.Contains(2)) ? Fail : Pass);

        Assert.Equal(ConclusionKind.GlobalMinimum, conclusion.Kind);
        Assert.Equal([Set(0), Set(3), Set(1, 2)], conclusion.MinimalSets.Select(answer => answer.Edits));
        Assert.All(conclusion.MinimalSets, answer => Assert.True(answer.Confirmed));
    }

    [Fact]
    public void Unresolved_smaller_candidate_blocks_the_global_claim_only()
    {
        // {3} is no part of {0, 1, 2}, so the answer itself stays confirmed.
        Conclusion conclusion = Conclude(4, edits => edits == Set(3) ? Broken : Set(0, 1, 2) == edits || edits.Count == 4 ? Fail : Pass);

        Assert.Equal(ConclusionKind.LocalMinimum, conclusion.Kind);
        Assert.True(Assert.Single(conclusion.MinimalSets).Confirmed);
        Assert.Equal([Set(3)], conclusion.UnresolvedSmaller);
    }

    [Fact]
    public void Unresolved_neighbour_is_inconclusive()
    {
        Conclusion conclusion = Conclude(2, edits => edits == Set(1) ? Broken : edits.Count == 2 ? Fail : Pass);

        Assert.Equal(ConclusionKind.Inconclusive, conclusion.Kind);
        MinimalSet answer = Assert.Single(conclusion.MinimalSets);
        Assert.False(answer.Confirmed);
        Assert.Equal([Set(1)], answer.UnresolvedNeighbours);
        Assert.Equal([Set(1)], conclusion.UnresolvedAlternatives);
    }

    [Fact]
    public void Unresolved_sets_of_equal_or_larger_size_are_alternatives_unless_they_contain_an_answer()
    {
        Conclusion conclusion = Conclude(3, edits => edits.Contains(0) ? (edits.Count == 2 ? Broken : Fail) : edits.Count == 1 ? Pass : edits.Count == 0 ? Pass : Broken);

        Assert.Equal(ConclusionKind.GlobalMinimum, conclusion.Kind);
        Assert.Equal([Set(1, 2)], conclusion.UnresolvedAlternatives);
    }

    [Fact]
    public void Repeats_that_disagree_are_unresolved_without_a_vote()
    {
        var table = new VerdictTable(1);
        table.Add(Set(0), Fail);
        table.Add(Set(0), Fail);
        table.AddRecheck(Set(0), Pass);

        SubsetVerdict verdict = Assert.Single(table.Verdicts);
        Assert.Equal((Verdict.Unresolved, UnresolvedReason.ConflictingResults, 3), (verdict.Verdict, verdict.Reason, verdict.Runs));
        Assert.Equal("runs disagree: 1 Pass, 2 SameFailure", verdict.Detail);
    }

    [Fact]
    public void Nothing_is_confirmed_before_its_rechecks()
    {
        var table = new VerdictTable(1);
        table.Add(EditSet.Empty, Pass);
        table.Add(Set(0), Fail);
        Assert.Equal(ConclusionKind.Inconclusive, table.Conclude().Kind);

        table.AddRecheck(Set(0), Fail);
        table.AddRecheck(Set(0), Fail);
        Assert.Equal(ConclusionKind.Inconclusive, table.Conclude().Kind);
        Assert.Equal([EditSet.Empty], table.PendingRechecks());

        table.AddRecheck(EditSet.Empty, Pass);
        table.AddRecheck(EditSet.Empty, Pass);
        Assert.Equal(ConclusionKind.GlobalMinimum, table.Conclude().Kind);
    }

    [Fact]
    public void Combinations_that_never_ran_are_not_passes()
    {
        var table = new VerdictTable(2);
        table.Add(EditSet.Empty, Pass);
        table.Add(Set(0, 1), Fail);

        Assert.Equal([Set(1), Set(0)], table.Conclude().MinimalSets[0].UnresolvedNeighbours);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Random_complete_tables_match_brute_force(bool monotone)
    {
        var random = new Random(Seed);
        for (int round = 0; round < 300; round++)
        {
            int groupCount = random.Next(1, 7);
            HashSet<EditSet> failing = RandomFailures(random, groupCount, monotone);

            Conclusion conclusion = Conclude(groupCount, edits => failing.Contains(edits) ? Fail : Pass);

            EditSet[] expected = [.. BruteForceMinimalSets(groupCount, failing)];
            Assert.Equal(expected, conclusion.MinimalSets.Select(answer => answer.Edits));
            Assert.All(conclusion.MinimalSets, answer => Assert.True(answer.Confirmed));
            Assert.Equal(ConclusionKind.GlobalMinimum, conclusion.Kind);
        }
    }

    /// <summary>
    /// Hides random verdicts and checks every claim against the truth behind them. Whatever a hidden set would have
    /// shown, a claim must still hold.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Random_unresolved_sets_never_produce_a_false_claim(bool monotone)
    {
        var random = new Random(Seed);
        var seen = new HashSet<ConclusionKind>();
        for (int round = 0; round < 1000; round++)
        {
            int groupCount = random.Next(1, 7);
            HashSet<EditSet> failing = RandomFailures(random, groupCount, monotone);
            int oneIn = random.Next(2, 12);
            HashSet<EditSet> hidden =
                [.. EditSet.All(groupCount).Where(edits => edits.Count > 0 && edits.Count < groupCount && random.Next(oneIn) == 0)];

            Conclusion conclusion = Conclude(groupCount, edits => hidden.Contains(edits) ? Broken : failing.Contains(edits) ? Fail : Pass);

            seen.Add(conclusion.Kind);
            foreach (MinimalSet answer in conclusion.MinimalSets.Where(answer => answer.Confirmed))
            {
                Assert.Contains(answer.Edits, failing);
                Assert.All(answer.Edits.DirectSubsets, edits => Assert.DoesNotContain(edits, failing));
            }

            if (conclusion.Kind == ConclusionKind.GlobalMinimum)
            {
                int size = conclusion.MinimalSets.Where(answer => answer.Confirmed).Min(answer => answer.Edits.Count);
                Assert.Equal(failing.Min(edits => edits.Count), size);
            }

            // Every true minimum that was missed is named as a possibility.
            EditSet[] named =
                [.. conclusion.MinimalSets.Select(answer => answer.Edits), .. conclusion.UnresolvedSmaller, .. conclusion.UnresolvedAlternatives];
            Assert.All(
                BruteForceMinimalSets(groupCount, failing).Where(edits => edits.Count == failing.Min(set => set.Count)),
                edits => Assert.Contains(edits, named));
        }

        Assert.Equal([ConclusionKind.GlobalMinimum, ConclusionKind.LocalMinimum, ConclusionKind.Inconclusive], seen.Order());
    }

    private static Conclusion Conclude(int groupCount, Func<EditSet, TrialResult> truth)
    {
        var table = new VerdictTable(groupCount);
        foreach (EditSet edits in EditSet.All(groupCount))
        {
            table.Add(edits, truth(edits));
        }

        while (table.PendingRechecks() is [EditSet next, ..])
        {
            table.AddRecheck(next, truth(next));
        }

        return table.Conclude();
    }

    /// <summary>Random failing sets. The empty set always passes and the full set always fails, as in a real search.</summary>
    private static HashSet<EditSet> RandomFailures(Random random, int groupCount, bool monotone)
    {
        EditSet[] all = [.. EditSet.All(groupCount)];
        int oneIn = random.Next(2, 20);
        HashSet<EditSet> failing = [EditSet.Full(groupCount), .. all.Where(edits => edits.Count > 0 && random.Next(oneIn) == 0)];
        return monotone ? [.. all.Where(edits => failing.Any(cause => cause == edits || cause.IsProperSubsetOf(edits)))] : failing;
    }

    /// <summary>Works on plain lists of positions, so that a mistake in <see cref="EditSet"/> cannot hide itself.</summary>
    private static IEnumerable<EditSet> BruteForceMinimalSets(int groupCount, HashSet<EditSet> failing)
    {
        int[][] sets = [.. failing.Select(edits => edits.Positions.ToArray())];
        return EditSet.All(groupCount).Where(failing.Contains).Where(edits =>
        {
            int[] own = [.. edits.Positions];
            return !sets.Any(other => other.Length < own.Length && other.All(own.Contains));
        });
    }
}
