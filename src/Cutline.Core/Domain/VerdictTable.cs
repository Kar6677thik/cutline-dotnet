namespace Cutline.Core.Domain;

/// <param name="Edits">The combination.</param>
/// <param name="Verdict">What all of its runs agree on.</param>
/// <param name="Reason">Why it is unresolved, or null.</param>
/// <param name="Detail">One line for the reader, or null.</param>
/// <param name="Runs">Number of runs behind the verdict.</param>
public sealed record SubsetVerdict(EditSet Edits, Verdict Verdict, UnresolvedReason? Reason, string? Detail, int Runs);

/// <summary>A failing combination without a failing subset.</summary>
/// <param name="Edits">The combination.</param>
/// <param name="Confirmed">True when it failed, and every direct subset passed, in every run including the rechecks.</param>
/// <param name="UnresolvedNeighbours">Direct subsets without a verdict. They decide whether an edit is needed.</param>
public sealed record MinimalSet(EditSet Edits, bool Confirmed, IReadOnlyList<EditSet> UnresolvedNeighbours);

public enum ConclusionKind
{
    /// <summary>A confirmed set exists and every smaller combination passed.</summary>
    GlobalMinimum,

    /// <summary>A confirmed set exists, but a smaller combination has no passing verdict.</summary>
    LocalMinimum,

    /// <summary>The failure was reproduced, but no candidate could be confirmed.</summary>
    Inconclusive,

    /// <summary>The baseline did not pass, or all edits together did not show the target failure twice.</summary>
    NotReproduced,

    /// <summary>The search was interrupted. It supports no claim.</summary>
    Cancelled,
}

/// <param name="Kind">The strongest claim the verdicts support.</param>
/// <param name="MinimalSets">All candidates, smaller ones first. Confirmed ones of equal size are ties.</param>
/// <param name="UnresolvedSmaller">Combinations smaller than the smallest confirmed set that did not pass.</param>
/// <param name="UnresolvedAlternatives">Other unresolved combinations that could still hide another minimal set.</param>
public sealed record Conclusion(
    ConclusionKind Kind,
    IReadOnlyList<MinimalSet> MinimalSets,
    IReadOnlyList<EditSet> UnresolvedSmaller,
    IReadOnlyList<EditSet> UnresolvedAlternatives)
{
    /// <summary>A conclusion without any claim about a combination.</summary>
    public static Conclusion Without(ConclusionKind kind) => new(kind, [], [], []);
}

/// <summary>
/// Collects the verdict of every combination and says what they prove together. It assumes nothing about combinations
/// it has no verdict for, and does not assume that more edits keep a failure. See ADR-0004.
/// </summary>
public sealed class VerdictTable(int groupCount)
{
    /// <summary>Extra runs for a candidate and its direct subsets.</summary>
    public const int Rechecks = 2;

    private readonly Dictionary<EditSet, List<TrialResult>> _results = [];
    private readonly Dictionary<EditSet, int> _rechecks = [];

    /// <summary>Verdicts of all combinations that ran, smaller ones first.</summary>
    public IReadOnlyList<SubsetVerdict> Verdicts => [.. EditSet.All(groupCount).Where(_results.ContainsKey).Select(Combine)];

    public void Add(EditSet edits, TrialResult result)
    {
        if (!_results.TryGetValue(edits, out List<TrialResult>? results))
        {
            _results[edits] = results = [];
        }

        results.Add(result);
    }

    /// <summary>Adds a repeat. A combination counts as rechecked after <see cref="Rechecks"/> of them.</summary>
    public void AddRecheck(EditSet edits, TrialResult result)
    {
        Add(edits, result);
        _rechecks[edits] = _rechecks.GetValueOrDefault(edits) + 1;
    }

    /// <summary>Repeats that disagree are unresolved. There is no majority vote.</summary>
    public Verdict Of(EditSet edits) => _results.ContainsKey(edits) ? Combine(edits).Verdict : Verdict.Unresolved;

    /// <summary>The candidates and their direct subsets that still have to run again.</summary>
    public IReadOnlyList<EditSet> PendingRechecks() =>
    [
        .. Candidates().SelectMany(candidate => candidate.DirectSubsets.Prepend(candidate))
            .Distinct().Where(edits => !IsRechecked(edits)),
    ];

    public Conclusion Conclude()
    {
        MinimalSet[] candidates = [.. Candidates().Select(Examine)];
        MinimalSet[] confirmed = [.. candidates.Where(candidate => candidate.Confirmed)];
        if (confirmed.Length == 0)
        {
            return new Conclusion(ConclusionKind.Inconclusive, candidates, [], Unresolved(_ => true));
        }

        int size = confirmed.Min(candidate => candidate.Edits.Count);
        EditSet[] smaller = [.. EditSet.All(groupCount).Where(edits => edits.Count < size && Of(edits) != Verdict.Pass)];
        return new Conclusion(
            smaller.Length == 0 ? ConclusionKind.GlobalMinimum : ConclusionKind.LocalMinimum,
            candidates,
            smaller,
            Unresolved(edits => edits.Count >= size && !confirmed.Any(answer => answer.Edits.IsProperSubsetOf(edits))));
    }

    private IEnumerable<EditSet> Candidates()
    {
        EditSet[] failing = [.. EditSet.All(groupCount).Where(edits => Of(edits) == Verdict.SameFailure)];
        return failing.Where(edits => !failing.Any(other => other.IsProperSubsetOf(edits)));
    }

    private bool IsRechecked(EditSet edits) => _rechecks.GetValueOrDefault(edits) >= Rechecks;

    private MinimalSet Examine(EditSet candidate)
    {
        EditSet[] unresolved = [.. candidate.DirectSubsets.Where(edits => Of(edits) == Verdict.Unresolved)];
        bool rechecked = candidate.DirectSubsets.Prepend(candidate).All(IsRechecked);
        return new MinimalSet(candidate, rechecked && unresolved.Length == 0, unresolved);
    }

    private EditSet[] Unresolved(Func<EditSet, bool> matters) =>
        [.. EditSet.All(groupCount).Where(edits => Of(edits) == Verdict.Unresolved && matters(edits))];

    private SubsetVerdict Combine(EditSet edits)
    {
        List<TrialResult> results = _results[edits];
        TrialResult first = results[0];
        if (results.All(result => result.Verdict == first.Verdict))
        {
            return new SubsetVerdict(edits, first.Verdict, first.Reason, first.Detail, results.Count);
        }

        string counts = string.Join(", ", results.GroupBy(result => result.Verdict).OrderBy(group => group.Key)
            .Select(group => $"{group.Count()} {group.Key}"));
        return new SubsetVerdict(edits, Verdict.Unresolved, UnresolvedReason.ConflictingResults, $"runs disagree: {counts}", results.Count);
    }
}
