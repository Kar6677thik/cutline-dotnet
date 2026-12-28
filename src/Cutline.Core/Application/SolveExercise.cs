using Cutline.Core.Domain;

namespace Cutline.Core.Application;

/// <param name="FixtureDirectory">Absolute folder with the exercise.</param>
/// <param name="TrialLimit">Time limit for each trial.</param>
public sealed record WhodunitRequest(string FixtureDirectory, TimeSpan TrialLimit);

/// <summary>Why a trial ran.</summary>
public enum TrialPurpose
{
    /// <summary>Shows that the exercise works: the baseline passes and all edits together fail.</summary>
    Precondition,
    Search,
    Recheck,
}

/// <param name="Sequence">Order of execution, from 1.</param>
/// <param name="Edits">The combination.</param>
/// <param name="Purpose">Why it ran.</param>
/// <param name="Result">What it showed.</param>
/// <param name="Duration">How long it took.</param>
public sealed record TrialRecord(int Sequence, EditSet Edits, TrialPurpose Purpose, TrialResult Result, TimeSpan Duration);

/// <param name="Exercise">The exercise as it was read.</param>
/// <param name="Guess">What the user expected, or null.</param>
/// <param name="Conclusion">What the verdicts support.</param>
/// <param name="Verdicts">One verdict for each combination that ran.</param>
/// <param name="Trials">Every finished trial in order.</param>
/// <param name="OriginalUnchanged">Whether the fixture has the same content and write times as before.</param>
/// <param name="StartedAt">Start of the first trial.</param>
/// <param name="WallTime">From the first trial to the conclusion.</param>
public sealed record WhodunitReport(
    Exercise Exercise,
    EditSet? Guess,
    Conclusion Conclusion,
    IReadOnlyList<SubsetVerdict> Verdicts,
    IReadOnlyList<TrialRecord> Trials,
    bool OriginalUnchanged,
    DateTimeOffset StartedAt,
    TimeSpan WallTime)
{
    /// <summary>Null without a guess, or when the search gives no answer to compare it with.</summary>
    public bool? GuessIsCorrect => Guess is not { } guess || Conclusion.Kind != ConclusionKind.GlobalMinimum
        ? null
        : Conclusion.MinimalSets.Any(answer => answer.Confirmed && answer.Edits == guess);
}

/// <summary>
/// Finds the smallest combinations of edits that reproduce the target failure by trying all of them. Trials run one
/// at a time on copies; the original fixture is only read.
/// </summary>
/// <param name="exercises">Reads and checks the fixture.</param>
/// <param name="guesses">Asks the user before anything is revealed.</param>
/// <param name="runner">Runs one combination.</param>
/// <param name="onTrial">Receives each finished trial, so that a long search shows progress.</param>
/// <param name="clock">Source of time.</param>
public sealed class SolveExercise(
    IExerciseSource exercises,
    IGuessSource guesses,
    ITrialRunner runner,
    Action<Exercise, TrialRecord> onTrial,
    TimeProvider clock)
{
    private const int ReproductionRuns = 2;

    /// <summary>
    /// Returns a partial report when it is cancelled after the first trial has started. Before that there is nothing
    /// to report, and the cancellation is thrown.
    /// </summary>
    public async Task<WhodunitReport> ExecuteAsync(WhodunitRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        Exercise exercise = exercises.Read(request.FixtureDirectory);
        EditSet? guess = await guesses.AskAsync(exercise, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        string before = exercises.Fingerprint(request.FixtureDirectory);
        DateTimeOffset startedAt = clock.GetUtcNow();
        long started = clock.GetTimestamp();
        var search = new Search(exercise, request.TrialLimit, runner, onTrial, cancellationToken);
        Conclusion conclusion;
        try
        {
            conclusion = await search.RunAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            conclusion = Conclusion.Without(ConclusionKind.Cancelled);
        }

        TimeSpan wallTime = clock.GetElapsedTime(started);
        return new WhodunitReport(
            exercise,
            guess,
            conclusion,
            search.Table.Verdicts,
            search.Trials,
            exercises.Fingerprint(request.FixtureDirectory) == before,
            startedAt,
            wallTime);
    }

    private sealed class Search(
        Exercise exercise,
        TimeSpan trialLimit,
        ITrialRunner runner,
        Action<Exercise, TrialRecord> onTrial,
        CancellationToken cancellationToken)
    {
        private readonly List<TrialRecord> _trials = [];

        public VerdictTable Table { get; } = new(exercise.Groups.Count);

        public IReadOnlyList<TrialRecord> Trials => _trials;

        public async Task<Conclusion> RunAsync()
        {
            EditSet full = EditSet.Full(exercise.Groups.Count);
            if (!await ShowsAsync(EditSet.Empty, Verdict.Pass).ConfigureAwait(false))
            {
                return Conclusion.Without(ConclusionKind.NotReproduced);
            }

            for (int run = 0; run < ReproductionRuns; run++)
            {
                if (!await ShowsAsync(full, Verdict.SameFailure).ConfigureAwait(false))
                {
                    return Conclusion.Without(ConclusionKind.NotReproduced);
                }
            }

            foreach (EditSet edits in SearchOrder().Where(edits => edits != EditSet.Empty && edits != full))
            {
                Table.Add(edits, await TryAsync(edits, TrialPurpose.Search).ConfigureAwait(false));
            }

            // A recheck can turn a candidate into an unresolved set, which makes candidates of its supersets.
            while (Table.PendingRechecks() is [EditSet next, ..])
            {
                Table.AddRecheck(next, await TryAsync(next, TrialPurpose.Recheck).ConfigureAwait(false));
            }

            return Table.Conclude();
        }

        // Smaller combinations first. The seed fixes the order of equally large ones without favouring the manifest order.
        private IEnumerable<EditSet> SearchOrder()
        {
            var random = new Random(exercise.Seed);
            foreach (IGrouping<int, EditSet> sameSize in EditSet.All(exercise.Groups.Count).GroupBy(edits => edits.Count))
            {
                EditSet[] shuffled = [.. sameSize];
                random.Shuffle(shuffled);
                foreach (EditSet edits in shuffled)
                {
                    yield return edits;
                }
            }
        }

        private async Task<bool> ShowsAsync(EditSet edits, Verdict expected)
        {
            TrialResult result = await TryAsync(edits, TrialPurpose.Precondition).ConfigureAwait(false);
            Table.Add(edits, result);
            return result.Verdict == expected;
        }

        private async Task<TrialResult> TryAsync(EditSet edits, TrialPurpose purpose)
        {
            cancellationToken.ThrowIfCancellationRequested();
            TrialEvidence evidence = await runner.RunAsync(exercise, edits, trialLimit, cancellationToken).ConfigureAwait(false);
            TrialResult result = TrialJudge.Judge(exercise.Target, evidence);
            var record = new TrialRecord(_trials.Count + 1, edits, purpose, result, evidence.Duration);
            _trials.Add(record);
            onTrial(exercise, record);
            return result;
        }
    }
}
