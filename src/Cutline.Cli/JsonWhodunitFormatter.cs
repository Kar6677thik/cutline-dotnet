using Cutline.Core.Application;
using Cutline.Core.Domain;

namespace Cutline.Cli;

/// <summary>
/// The machine-readable contract of <c>whodunit</c>, versioned separately from the other commands. It is written field
/// by field so that renaming a domain type cannot change it.
/// </summary>
internal static class JsonWhodunitFormatter
{
    private const int SchemaVersion = 1;

    public static string Format(WhodunitReport report)
    {
        Exercise exercise = report.Exercise;
        IReadOnlyList<string>[] Names(IEnumerable<EditSet> sets) => [.. sets.Select(exercise.NamesOf)];

        return JsonOutput.Serialize(new
        {
            SchemaVersion,
            Exercise = exercise.Name,
            exercise.Sdk,
            exercise.Seed,
            Target = new
            {
                exercise.Target.Test,
                Signature = new
                {
                    exercise.Target.Signature.Assertion,
                    exercise.Target.Signature.Expected,
                    exercise.Target.Signature.Actual,
                },
            },
            Groups = exercise.Groups.Select(group => new
            {
                group.Id,
                group.Title,
                Edits = group.Edits.Select(edit => new { edit.Name, edit.File }),
            }),
            Guess = report.Guess is { } guess ? new { Groups = exercise.NamesOf(guess), Correct = report.GuessIsCorrect } : null,
            Conclusion = Labels.Of(report.Conclusion.Kind),
            MinimalSets = report.Conclusion.MinimalSets.Select(answer => new
            {
                Groups = exercise.NamesOf(answer.Edits),
                answer.Confirmed,
                UnresolvedNeighbours = Names(answer.UnresolvedNeighbours),
            }),
            UnresolvedSmaller = Names(report.Conclusion.UnresolvedSmaller),
            UnresolvedAlternatives = Names(report.Conclusion.UnresolvedAlternatives),
            Combinations = new
            {
                Possible = 1 << exercise.Groups.Count,
                Evaluated = report.Verdicts.Count,
                Pass = report.Verdicts.Count(item => item.Verdict == Verdict.Pass),
                SameFailure = report.Verdicts.Count(item => item.Verdict == Verdict.SameFailure),
                Unresolved = report.Verdicts.Count(item => item.Verdict == Verdict.Unresolved),
            },
            Verdicts = report.Verdicts.Select(item => new
            {
                Groups = exercise.NamesOf(item.Edits),
                Verdict = Labels.Of(item.Verdict),
                Reason = Reason(item.Reason),
                item.Detail,
                item.Runs,
            }),
            Trials = report.Trials.Select(trial => new
            {
                trial.Sequence,
                Groups = exercise.NamesOf(trial.Edits),
                Purpose = Labels.Of(trial.Purpose),
                Verdict = Labels.Of(trial.Result.Verdict),
                Reason = Reason(trial.Result.Reason),
                trial.Result.Detail,
                trial.Result.OtherFailures,
                WallMs = Milliseconds(trial.Duration),
            }),
            report.OriginalUnchanged,
            report.StartedAt,
            WallMs = Milliseconds(report.WallTime),
        });
    }

    private static string? Reason(UnresolvedReason? reason) => reason is { } value ? Labels.Of(value) : null;

    private static double Milliseconds(TimeSpan time) => Math.Round(time.TotalMilliseconds);
}
