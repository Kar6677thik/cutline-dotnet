namespace Cutline.Core.Domain;

/// <summary>Project orders that are evaluated offline only. No command runs tests in one of these orders.</summary>
public enum SchedulePolicy
{
    /// <summary>The order of the solution file.</summary>
    Declared,

    /// <summary>The project that failed most recently first.</summary>
    RecentFailureFirst,

    /// <summary>The project with the shortest typical duration first.</summary>
    ShortestFirst,

    /// <summary>The project closest to a changed project first.</summary>
    ReferenceDistanceFirst,
}

/// <summary>What is known about a suite before a run. Null means unknown.</summary>
/// <param name="Suite">Project path.</param>
/// <param name="DeclaredPosition">Position in the solution file.</param>
/// <param name="ReferenceDistance">Project references to the nearest change.</param>
/// <param name="RunsSinceFailure">Earlier runs since the last failure; zero means the previous run failed.</param>
/// <param name="TypicalDuration">Duration seen in earlier runs.</param>
public sealed record SuiteFacts(
    string Suite,
    int DeclaredPosition,
    int? ReferenceDistance,
    int? RunsSinceFailure,
    TimeSpan? TypicalDuration);

/// <summary>What one real run showed about a suite.</summary>
/// <param name="Suite">Project path.</param>
/// <param name="Duration">Measured duration.</param>
/// <param name="FirstFailure">Offset of the first failed test from the start of the suite; null when none failed.</param>
/// <param name="Failures">Number of failed tests.</param>
public sealed record ObservedSuite(string Suite, TimeSpan Duration, TimeSpan? FirstFailure, int Failures);

/// <param name="Makespan">Time until the last suite finished.</param>
/// <param name="FirstFailure">Time until the first failed test; null when nothing failed.</param>
/// <param name="Failures">Number of failed tests, which no order can change.</param>
public sealed record ReplayResult(TimeSpan Makespan, TimeSpan? FirstFailure, int Failures)
{
    /// <summary>Time until a developer knows something: a failure, or that there is none.</summary>
    public TimeSpan FirstFailureOrAllClear => FirstFailure ?? Makespan;
}

/// <summary>Orders suites and replays measured durations in that order.</summary>
public static class SuiteSchedule
{
    /// <summary>Suites without the fact a policy needs go last; ties and unknowns keep the declared order.</summary>
    public static IReadOnlyList<string> Order(SchedulePolicy policy, IEnumerable<SuiteFacts> suites) =>
    [
        .. suites
            .OrderBy(suite => policy switch
            {
                SchedulePolicy.RecentFailureFirst => suite.RunsSinceFailure ?? long.MaxValue,
                SchedulePolicy.ShortestFirst => suite.TypicalDuration?.Ticks ?? long.MaxValue,
                SchedulePolicy.ReferenceDistanceFirst => suite.ReferenceDistance ?? long.MaxValue,
                _ => 0L,
            })
            .ThenBy(suite => suite.DeclaredPosition)
            .Select(suite => suite.Suite),
    ];

    /// <summary>
    /// Gives each suite in turn to the worker that is free first. It assumes a suite takes as long as it was
    /// measured to take, whatever runs beside it, so results are comparable only between equal worker budgets.
    /// </summary>
    public static ReplayResult Replay(IReadOnlyList<ObservedSuite> ordered, int workers)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        ArgumentOutOfRangeException.ThrowIfLessThan(workers, 1);

        var free = new TimeSpan[workers];
        TimeSpan? firstFailure = null;
        foreach (ObservedSuite suite in ordered)
        {
            int worker = Array.IndexOf(free, free.Min());
            if (free[worker] + suite.FirstFailure is { } failure && !(firstFailure <= failure))
            {
                firstFailure = failure;
            }

            free[worker] += suite.Duration;
        }

        return new ReplayResult(free.Max(), firstFailure, ordered.Sum(suite => suite.Failures));
    }
}
