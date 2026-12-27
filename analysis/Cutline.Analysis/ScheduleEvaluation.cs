using Cutline.Core.Domain;

namespace Cutline.Analysis;

/// <summary>One captured run with its live numbers and the replays computed from it. Times are in seconds.</summary>
/// <param name="Source">The event everything here is derived from.</param>
/// <param name="LiveMakespan">From the start of <c>dotnet test</c> to its end.</param>
/// <param name="LiveFirstFailure">From the start of <c>dotnet test</c> to the first failed test.</param>
/// <param name="PhaseMakespan">From the start of the first suite to the end of the last one.</param>
/// <param name="PhaseFirstFailure">From the start of the first suite to the first failed test.</param>
/// <param name="ExistingReplay">Replay in the order MSBuild really started the suites.</param>
/// <param name="Replays">Replay per offline policy.</param>
/// <param name="WithoutHistory">Policies that had no useful fact and fell back to the declared order.</param>
internal sealed record EvaluatedRun(
    BenchEvent Source,
    double LiveMakespan,
    double? LiveFirstFailure,
    double PhaseMakespan,
    double? PhaseFirstFailure,
    ReplayResult ExistingReplay,
    IReadOnlyDictionary<SchedulePolicy, ReplayResult> Replays,
    IReadOnlySet<SchedulePolicy> WithoutHistory)
{
    public int Failures => ExistingReplay.Failures;
}

/// <summary>
/// Replays the measured suite durations of each run under every policy, with the worker budget of that run. A policy
/// sees only what was known before the run: earlier runs of the same repetition and budget, and the plan of the edit.
/// </summary>
internal static class ScheduleEvaluation
{
    public static IReadOnlyList<EvaluatedRun> Evaluate(IReadOnlyList<BenchEvent> events)
    {
        var evaluated = new List<EvaluatedRun>();
        foreach (IGrouping<int, BenchEvent> repetition in events.GroupBy(item => item.Repetition))
        {
            Dictionary<string, PlanFacts> plans = repetition
                .Where(item => item.Kind == EventKind.Plan && item.Error is null)
                .ToDictionary(item => item.Scenario, item => item.Plan!, StringComparer.Ordinal);
            foreach (IGrouping<int, BenchEvent> budget in repetition
                .Where(item => item.Kind == EventKind.Cutline && item.Error is null)
                .GroupBy(item => item.Workers))
            {
                var history = new List<RunFacts>();
                foreach (BenchEvent item in budget.OrderBy(item => item.Sequence))
                {
                    if (!item.WarmUp && plans.TryGetValue(item.Scenario, out PlanFacts? plan))
                    {
                        evaluated.Add(Evaluate(item, plan, history));
                    }

                    history.Add(item.Run!);
                }
            }
        }

        return evaluated;
    }

    private static EvaluatedRun Evaluate(BenchEvent item, PlanFacts plan, List<RunFacts> history)
    {
        RunFacts run = item.Run!;
        Dictionary<string, ObservedSuite> observed = run.Suites.ToDictionary(suite => suite.Project, Observe, StringComparer.Ordinal);
        DateTimeOffset phaseStart = run.Suites.Min(suite => suite.StartedAt!.Value);
        DateTimeOffset phaseEnd = run.Suites.Max(suite => suite.FinishedAt!.Value);
        DateTimeOffset? firstFailure = run.Suites.Min(suite => suite.FirstFailure);

        SuiteFacts[] facts = [.. run.Suites.Select(suite => FactsBefore(suite.Project, plan, history))];
        var replays = new Dictionary<SchedulePolicy, ReplayResult>();
        var withoutHistory = new HashSet<SchedulePolicy>();
        foreach (SchedulePolicy policy in Enum.GetValues<SchedulePolicy>())
        {
            replays[policy] = SuiteSchedule.Replay(
                [.. SuiteSchedule.Order(policy, facts).Select(suite => observed[suite])], item.Workers);
        }

        if (facts.All(suite => suite.RunsSinceFailure is null))
        {
            withoutHistory.Add(SchedulePolicy.RecentFailureFirst);
        }

        if (facts.All(suite => suite.TypicalDuration is null))
        {
            withoutHistory.Add(SchedulePolicy.ShortestFirst);
        }

        if (facts.All(suite => suite.ReferenceDistance is null))
        {
            withoutHistory.Add(SchedulePolicy.ReferenceDistanceFirst);
        }

        return new EvaluatedRun(
            item,
            (run.FinishedAt - run.StartedAt).TotalSeconds,
            (firstFailure - run.StartedAt)?.TotalSeconds,
            (phaseEnd - phaseStart).TotalSeconds,
            (firstFailure - phaseStart)?.TotalSeconds,
            SuiteSchedule.Replay(
                [.. run.Suites.OrderBy(suite => suite.StartedAt).ThenBy(suite => suite.Project, StringComparer.Ordinal).Select(suite => observed[suite.Project])],
                item.Workers),
            replays,
            withoutHistory);
    }

    private static ObservedSuite Observe(SuiteTiming suite) => new(
        suite.Project,
        suite.FinishedAt!.Value - suite.StartedAt!.Value,
        suite.FirstFailure - suite.StartedAt,
        suite.Failures);

    private static SuiteFacts FactsBefore(string project, PlanFacts plan, List<RunFacts> history)
    {
        SuiteTiming[] earlier = [.. history.SelectMany(run => run.Suites).Where(suite => suite.Project == project)];
        int lastFailure = Array.FindLastIndex(earlier, suite => suite.Failures > 0);
        Spread? typical = Spread.Of(earlier.Select(suite => (suite.FinishedAt!.Value - suite.StartedAt!.Value).TotalSeconds));
        int position = plan.DeclaredOrder.ToList().IndexOf(project);
        return new SuiteFacts(
            project,
            position < 0 ? int.MaxValue : position,
            plan.Distances.GetValueOrDefault(project),
            lastFailure < 0 ? null : earlier.Length - 1 - lastFailure,
            typical is null ? null : TimeSpan.FromSeconds(typical.Median));
    }
}
