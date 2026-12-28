using System.Globalization;
using System.Text;
using Cutline.Core.Application;
using Cutline.Core.Domain;

namespace Cutline.Cli;

internal sealed partial class TextFormatter
{
    /// <summary>One line of progress for stderr.</summary>
    public static string FormatProgress(Exercise exercise, TrialRecord trial) =>
        $"trial {trial.Sequence.ToString(CultureInfo.InvariantCulture)}, {Labels.Of(trial.Purpose)}: "
        + $"{Describe(exercise, trial.Edits)}: {Describe(trial.Result.Verdict, trial.Result.Reason, trial.Result.Detail)} in {Seconds(trial.Duration)}";

    public string FormatWhodunit(WhodunitReport report)
    {
        Exercise exercise = report.Exercise;
        Conclusion conclusion = report.Conclusion;
        var text = new StringBuilder();
        AppendLine(text, 0, $"exercise: {exercise.Name}");
        AppendLine(text, 0, $"target test: {exercise.Target.Test}");
        AppendLine(text, 0, $"target failure: {exercise.Target.Signature}");
        if (report.Guess is { } guess)
        {
            string result = report.GuessIsCorrect switch { true => "correct", false => "not the answer", null => "cannot be judged" };
            AppendLine(text, 0, $"guess: {Describe(exercise, guess)}, {result}");
        }

        AppendLine(text, 0, $"conclusion: {Labels.Of(conclusion.Kind)}, {Explain(report)}");

        if (conclusion.MinimalSets.Count > 0)
        {
            AppendHeading(text, "Minimal sets: each reproduces the target failure, and no failing set lies inside it");
            foreach (MinimalSet answer in conclusion.MinimalSets)
            {
                AppendLine(text, 1, $"- {Describe(exercise, answer.Edits)}: {(answer.Confirmed ? "confirmed" : "inconclusive")}");
                foreach (int position in answer.Edits.Positions)
                {
                    AppendLine(text, 2, $"{exercise.Groups[position].Id}: {exercise.Groups[position].Title}");
                }

                foreach (EditSet neighbour in answer.UnresolvedNeighbours)
                {
                    AppendLine(text, 2, $"undecided without a verdict for {Describe(exercise, neighbour)}");
                }
            }
        }

        if (conclusion.Kind == ConclusionKind.NotReproduced)
        {
            AppendSets(text, "Preconditions", report, [.. report.Verdicts.Select(item => item.Edits)]);
        }

        AppendSets(text, "Smaller combinations without a pass: they block a global minimum", report, conclusion.UnresolvedSmaller);
        AppendSets(text, "Unresolved alternatives: they could hide another minimal set", report, conclusion.UnresolvedAlternatives);

        AppendHeading(text, $"Verdicts: {report.Verdicts.Count} of {1 << exercise.Groups.Count} combinations, {report.Trials.Count} trial(s)");
        foreach (IGrouping<int, SubsetVerdict> sameSize in report.Verdicts.GroupBy(item => item.Edits.Count))
        {
            AppendLine(text, 1, $"{sameSize.Key} edit group(s): {string.Join(", ", Enum.GetValues<Verdict>()
                .Select(verdict => $"{sameSize.Count(item => item.Verdict == verdict)} {Labels.Of(verdict)}"))}");
        }

        text.Append('\n');
        AppendLine(text, 0, $"wall time: {Seconds(report.WallTime)}");
        AppendLine(text, 0, $"original fixture: {(report.OriginalUnchanged ? "unchanged" : "CHANGED during the search, by something other than Cutline")}");
        AppendLine(text, 0, "scope: these edits, this test and this SDK only; it proves no cause outside the exercise");
        return text.ToString();
    }

    private static string Explain(WhodunitReport report) => report.Conclusion.Kind switch
    {
        ConclusionKind.GlobalMinimum when report.Conclusion.UnresolvedAlternatives.Count > 0 =>
            "no smaller combination reproduces the failure; equally small ones may be unresolved",
        ConclusionKind.GlobalMinimum => "no smaller combination reproduces the failure",
        ConclusionKind.LocalMinimum => "every edit in a confirmed set is needed, but a smaller combination is unresolved",
        ConclusionKind.Inconclusive => "the failure was reproduced, but no minimal set could be confirmed",
        ConclusionKind.NotReproduced => "the baseline must pass and all edits together must show the target failure twice",
        _ => "partial verdicts only, no claim",
    };

    private void AppendSets(StringBuilder text, string heading, WhodunitReport report, IReadOnlyList<EditSet> sets)
    {
        if (sets.Count == 0)
        {
            return;
        }

        AppendHeading(text, heading);
        foreach (EditSet edits in sets)
        {
            SubsetVerdict? item = report.Verdicts.FirstOrDefault(item => item.Edits == edits);
            AppendLine(text, 1, $"- {Describe(report.Exercise, edits)}: {(item is null ? "not run" : Describe(item.Verdict, item.Reason, item.Detail))}");
        }
    }

    private static string Describe(Exercise exercise, EditSet edits) =>
        edits == EditSet.Empty ? "{no edits}" : $"{{{string.Join(", ", exercise.NamesOf(edits))}}}";

    private static string Describe(Verdict verdict, UnresolvedReason? reason, string? detail) => reason is { } value
        ? $"{Labels.Of(verdict)}, {Labels.Of(value)}{(detail is null ? string.Empty : $" ({detail})")}"
        : Labels.Of(verdict);
}
