using System.Globalization;
using System.Text;
using Cutline.Core.Domain;

namespace Cutline.Analysis;

/// <summary>Writes the report from raw events only, so the same data always gives the same text.</summary>
internal static class ReportWriter
{
    private const string None = "n/a";

    private static readonly SchedulePolicy[] Policies = Enum.GetValues<SchedulePolicy>();

    public static string Write(string runId, IReadOnlyList<BenchEvent> events)
    {
        IReadOnlyList<EvaluatedRun> runs = ScheduleEvaluation.Evaluate(events);
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"""
            # Schedule evaluation: {runId}

            Generated from `{RawData.EventsFile}` by `analysis/Cutline.Analysis`; do not edit. Conditions are in `manifest.json`.
            Times are in seconds, written as median [minimum, maximum]. "Workers" is the MSBuild limit `-m`.

            **Live** numbers were measured. **Replay** numbers place the suite durations measured in one run in another
            order, with the same number of workers. No test was run in a replayed order, so a replay is not a
            measurement of that order.


            """);
        Events(text, events, runs);
        Live(text, events, runs);
        Overhead(text, events);
        ReplayFailing(text, runs);
        ReplayAll(text, runs);
        Conclusion(text, events, runs);
        return text.ToString();
    }

    private static void Events(StringBuilder text, IReadOnlyList<BenchEvent> events, IReadOnlyList<EvaluatedRun> runs)
    {
        BenchEvent[] errors = [.. events.Where(item => item.Error is not null)];
        text.Append("## Data\n\n");
        text.Append(CultureInfo.InvariantCulture,
            $"{events.Select(item => item.Repetition).Distinct().Count()} repetition(s), {events.Count} commands, {runs.Count} captured runs evaluated. ");
        text.Append(CultureInfo.InvariantCulture,
            $"Excluded: {events.Count(item => item.WarmUp)} warm-up command(s) that only create history, {errors.Length} command(s) with an error.\n\n");
        foreach (BenchEvent error in errors)
        {
            text.Append(CultureInfo.InvariantCulture,
                $"- repetition {error.Repetition}, command {error.Sequence} ({error.Kind}, {error.Scenario}): {error.Error}\n");
        }

        if (errors.Length > 0)
        {
            text.Append('\n');
        }
    }

    private static void Live(StringBuilder text, IReadOnlyList<BenchEvent> events, IReadOnlyList<EvaluatedRun> runs)
    {
        text.Append("## Live: existing execution through `cutline run`\n\n");
        text.Append("From the start of `dotnet test --no-build`. \"First signal\" is the first failure, or the end of the run when nothing failed.\n\n");
        Row(text, "Scenario", "Workers", "Runs", "Failed tests", "First failure", "First signal", "Makespan", "Same exit status as plain");
        Row(text, "---", "---:", "---:", "---:", "---:", "---:", "---:", "---:");
        foreach (IGrouping<(string Scenario, int Workers), EvaluatedRun> group in ByCondition(runs))
        {
            (int same, int pairs) = Parity(events, group.Key.Scenario, group.Key.Workers);
            Row(
                text,
                group.Key.Scenario,
                Number(group.Key.Workers),
                Number(group.Count()),
                string.Join(", ", group.Select(run => run.Failures).Distinct().Order().Select(Number)),
                Show(group.Select(run => run.LiveFirstFailure)),
                Show(group.Select(run => (double?)(run.LiveFirstFailure ?? run.LiveMakespan))),
                Show(group.Select(run => (double?)run.LiveMakespan)),
                $"{same} of {pairs}");
        }

        text.Append('\n');
    }

    private static void Overhead(StringBuilder text, IReadOnlyList<BenchEvent> events)
    {
        text.Append("## Diagnostic overhead\n\n");
        text.Append("Wall time of the whole process, seen from outside. Each difference pairs `cutline run` with the plain `dotnet test` of the same repetition, edit and budget.\n\n");
        Row(text, "Workers", "Pairs", "Plain `dotnet test`", "`cutline run`", "Difference", "Of which reported by Cutline itself");
        Row(text, "---:", "---:", "---:", "---:", "---:", "---:");
        foreach (IGrouping<int, (BenchEvent Plain, BenchEvent Cutline)> group in Pairs(events).GroupBy(pair => pair.Plain.Workers).OrderBy(group => group.Key))
        {
            Row(
                text,
                Number(group.Key),
                Number(group.Count()),
                Show(group.Select(pair => (double?)pair.Plain.WallMs / 1000)),
                Show(group.Select(pair => (double?)pair.Cutline.WallMs / 1000)),
                Show(group.Select(pair => (double?)(pair.Cutline.WallMs - pair.Plain.WallMs) / 1000)),
                Show(group.Select(pair => (double?)pair.Cutline.Run!.DiagnosticMs / 1000)));
        }

        text.Append(CultureInfo.InvariantCulture, $"\n`cutline plan`, needed only for reference distances: {Show(PlanCosts(events))}.\n\n");
    }

    private static void ReplayFailing(StringBuilder text, IReadOnlyList<EvaluatedRun> runs)
    {
        text.Append("## Replay: time to first failure on failing runs\n\n");
        text.Append("From the start of the first suite. \"Live\" and \"existing order, replayed\" describe the same runs; their difference is the error of the replay itself.\n\n");
        Row(text, ["Scenario", "Workers", "Runs", "Live", "Existing order, replayed", .. Policies.Select(Name)]);
        Row(text, ["---", "---:", "---:", "---:", "---:", .. Policies.Select(_ => "---:")]);
        foreach (IGrouping<(string Scenario, int Workers), EvaluatedRun> group in ByCondition(runs.Where(run => run.Failures > 0)))
        {
            Row(
                text,
                [
                    group.Key.Scenario, Number(group.Key.Workers), Number(group.Count()),
                    Show(group.Select(run => run.PhaseFirstFailure)),
                    Show(group.Select(run => run.ExistingReplay.FirstFailure?.TotalSeconds)),
                    .. Policies.Select(policy => Show(group.Select(run => run.Replays[policy].FirstFailure?.TotalSeconds))),
                ]);
        }

        text.Append('\n');
    }

    private static void ReplayAll(StringBuilder text, IReadOnlyList<EvaluatedRun> runs)
    {
        foreach ((string title, Func<ReplayResult, double> value, Func<EvaluatedRun, double> live) in new (string, Func<ReplayResult, double>, Func<EvaluatedRun, double>)[]
        {
            ("time to first failure or all-clear on all runs", replay => replay.FirstFailureOrAllClear.TotalSeconds, run => run.PhaseFirstFailure ?? run.PhaseMakespan),
            ("makespan on all runs", replay => replay.Makespan.TotalSeconds, run => run.PhaseMakespan),
        })
        {
            text.Append(CultureInfo.InvariantCulture, $"## Replay: {title}\n\n");
            Row(text, ["Workers", "Runs", "Live", "Existing order, replayed", .. Policies.Select(Name)]);
            Row(text, ["---:", "---:", "---:", "---:", .. Policies.Select(_ => "---:")]);
            foreach (IGrouping<int, EvaluatedRun> group in runs.GroupBy(run => run.Source.Workers).OrderBy(group => group.Key))
            {
                Row(
                    text,
                    [
                        Number(group.Key), Number(group.Count()),
                        Show(group.Select(run => (double?)live(run))),
                        Show(group.Select(run => (double?)value(run.ExistingReplay))),
                        .. Policies.Select(policy => Show(group.Select(run => (double?)value(run.Replays[policy])))),
                    ]);
            }

            text.Append('\n');
        }
    }

    private static void Conclusion(StringBuilder text, IReadOnlyList<BenchEvent> events, IReadOnlyList<EvaluatedRun> runs)
    {
        text.Append("""
            ## Does an order help on this workload?

            Change in time to first failure against the existing order, both replayed, paired by run; negative is faster.
            An order counts as a possible gain only when the median change is negative, larger than the median error of the
            replay, and faster in more than half of the runs. Reference distance also has to earn back the time of `cutline plan`.

            The edits were chosen by us, so pooled numbers describe this mix and not how often such edits happen. The table
            per edit above shows where an order was faster or slower.


            """);
        Row(text, "Workers", "Order", "Failing runs", "Change", "Faster / equal / slower", "Replay error", "Runs without usable facts", "Possible gain");
        Row(text, "---:", "---", "---:", "---:", "---:", "---:", "---:", "---");
        double planCost = Spread.Of(PlanCosts(events).OfType<double>())?.Median ?? 0;
        int gains = 0;
        foreach (IGrouping<int, EvaluatedRun> group in runs.Where(run => run.Failures > 0).GroupBy(run => run.Source.Workers).OrderBy(group => group.Key))
        {
            double error = Spread.Of(group.Select(run => Math.Abs(run.ExistingReplay.FirstFailure!.Value.TotalSeconds - run.PhaseFirstFailure!.Value)))!.Median;
            foreach (SchedulePolicy policy in Policies)
            {
                double[] changes = [.. group.Select(run => (run.Replays[policy].FirstFailure!.Value - run.ExistingReplay.FirstFailure!.Value).TotalSeconds)];
                Spread change = Spread.Of(changes)!;
                double cost = policy == SchedulePolicy.ReferenceDistanceFirst ? planCost : 0;
                int faster = changes.Count(value => value < 0);
                bool gain = change.Median + cost < 0 && -change.Median > error && faster * 2 > changes.Length;
                gains += gain ? 1 : 0;
                Row(
                    text,
                    Number(group.Key),
                    Name(policy),
                    Number(changes.Length),
                    change.ToString(),
                    $"{faster} / {changes.Count(value => value == 0)} / {changes.Count(value => value > 0)}",
                    error.ToString("0.00", CultureInfo.InvariantCulture),
                    Number(group.Count(run => run.WithoutHistory.Contains(policy))),
                    gain ? "yes" : "no");
            }
        }

        text.Append('\n').Append(gains == 0
            ? "No order shows a possible gain by this rule. This data does not justify changing how tests are run.\n"
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{gains} of the combinations above show a possible gain in replay. A replay is not a live measurement, so this does not justify changing how tests are run.\n"));
    }

    private static IEnumerable<IGrouping<(string Scenario, int Workers), EvaluatedRun>> ByCondition(IEnumerable<EvaluatedRun> runs) => runs
        .GroupBy(run => (run.Source.Scenario, run.Source.Workers))
        .OrderBy(group => group.Key.Scenario, StringComparer.Ordinal)
        .ThenBy(group => group.Key.Workers);

    private static IEnumerable<(BenchEvent Plain, BenchEvent Cutline)> Pairs(IReadOnlyList<BenchEvent> events)
    {
        BenchEvent[] usable = [.. events.Where(item => !item.WarmUp && item.Error is null)];
        return usable.Where(item => item.Kind == EventKind.Plain).Join(
            usable.Where(item => item.Kind == EventKind.Cutline),
            item => (item.Repetition, item.Scenario, item.Workers),
            item => (item.Repetition, item.Scenario, item.Workers),
            (plain, cutline) => (plain, cutline));
    }

    // Counts every pair, failed ones included: hiding a mismatch here would defeat the purpose.
    private static (int Same, int Pairs) Parity(IReadOnlyList<BenchEvent> events, string scenario, int workers)
    {
        ILookup<int, BenchEvent> byRepetition = events
            .Where(item => !item.WarmUp && item.Scenario == scenario && item.Workers == workers)
            .Where(item => item.Kind is EventKind.Plain or EventKind.Cutline)
            .ToLookup(item => item.Repetition);
        IGrouping<int, BenchEvent>[] pairs = [.. byRepetition.Where(group => group.Select(item => item.Kind).Distinct().Count() == 2)];
        return (pairs.Count(pair => pair.Select(item => item.ExitStatus).Distinct().Count() == 1), pairs.Length);
    }

    private static IEnumerable<double?> PlanCosts(IReadOnlyList<BenchEvent> events) => events
        .Where(item => item.Kind == EventKind.Plan && !item.WarmUp && item.Error is null)
        .Select(item => (double?)item.WallMs / 1000);

    private static string Name(SchedulePolicy policy) => policy switch
    {
        SchedulePolicy.Declared => "Declared",
        SchedulePolicy.RecentFailureFirst => "Recent failure first",
        SchedulePolicy.ShortestFirst => "Shortest first",
        _ => "Reference distance first",
    };

    private static string Show(IEnumerable<double?> values) => Spread.Of(values.OfType<double>())?.ToString() ?? None;

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static void Row(StringBuilder text, params string[] cells) =>
        text.Append("| ").AppendJoin(" | ", cells).Append(" |\n");
}
