using System.Text.Json;
using System.Text.Json.Serialization;
using Cutline.Core.Domain;

namespace Cutline.Analysis;

internal enum EventKind
{
    /// <summary><c>dotnet build</c> after an edit.</summary>
    Build,

    /// <summary><c>cutline plan --json</c>, which supplies reference distances.</summary>
    Plan,

    /// <summary><c>dotnet test</c> without Cutline.</summary>
    Plain,

    /// <summary><c>cutline run --json</c>, which supplies suite and test timing.</summary>
    Cutline,
}

internal sealed record TestFacts(string Id, string Name, string Outcome, double? DurationMs, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt);

internal sealed record SuiteTiming(string Project, Guid? RunId, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, IReadOnlyList<TestFacts> Tests)
{
    [JsonIgnore]
    public int Failures => Tests.Count(test => test.Outcome == "failed");

    [JsonIgnore]
    public DateTimeOffset? FirstFailure => Tests.Where(test => test.Outcome == "failed").Min(test => test.FinishedAt);
}

internal sealed record RunFacts(
    string Outcome,
    string Completeness,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    double DiagnosticMs,
    IReadOnlyList<string> Issues,
    IReadOnlyList<SuiteTiming> Suites);

/// <param name="Mode">Plan mode; only <c>evidence</c> carries distances.</param>
/// <param name="DeclaredOrder">Test projects in solution-file order.</param>
/// <param name="Distances">References to the nearest change; null where the plan knows no path.</param>
internal sealed record PlanFacts(string Mode, IReadOnlyList<string> DeclaredOrder, IReadOnlyDictionary<string, int?> Distances);

/// <summary>One executed command: one line of <c>events.jsonl</c>.</summary>
/// <param name="Repetition">Independent repetition, each with its own copy of the fixture.</param>
/// <param name="Sequence">Order of execution inside the repetition.</param>
/// <param name="Scenario">Name of the edit under test.</param>
/// <param name="Workers">MSBuild worker budget (<c>-m</c>).</param>
/// <param name="Kind">What was executed.</param>
/// <param name="WarmUp">True for the runs that only create history.</param>
/// <param name="StartedAt">Wall-clock start.</param>
/// <param name="WallMs">Elapsed time seen from outside the process.</param>
/// <param name="ExitStatus">Exit status of the command.</param>
/// <param name="ExpectedExitStatus">Exit status the scenario is built to produce.</param>
/// <param name="LoadAverage">One-minute load average of the machine just before the command.</param>
/// <param name="Run">Details of a <see cref="EventKind.Cutline"/> event.</param>
/// <param name="Plan">Details of a <see cref="EventKind.Plan"/> event.</param>
internal sealed record BenchEvent(
    int Repetition,
    int Sequence,
    string Scenario,
    int Workers,
    EventKind Kind,
    bool WarmUp,
    DateTimeOffset StartedAt,
    double WallMs,
    int ExitStatus,
    int ExpectedExitStatus,
    double? LoadAverage,
    RunFacts? Run = null,
    PlanFacts? Plan = null)
{
    /// <summary>Why the event cannot support a result, or null. Warm-up is a separate, planned exclusion.</summary>
    [JsonIgnore]
    public string? Error => this switch
    {
        _ when ExitStatus != ExpectedExitStatus => $"exit status {ExitStatus}, expected {ExpectedExitStatus}",
        { Kind: EventKind.Cutline, Run: null } or { Kind: EventKind.Plan, Plan: null } => "no machine-readable output",
        { Plan.Mode: not "evidence" and { } mode } => $"plan mode {mode}",
        { Run.Completeness: not "complete" and { } completeness } => $"completeness {completeness}",
        { Run.Suites: { } suites } when suites.Any(suite => suite.StartedAt is null || suite.FinishedAt is null
            || (suite.Failures > 0 && suite.FirstFailure is null)) => "timing evidence is incomplete",
        _ => null,
    };
}

internal static class RawData
{
    public const string EventsFile = "events.jsonl";

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static IReadOnlyList<BenchEvent> Read(string resultsDirectory) =>
    [
        .. File.ReadLines(Path.Combine(resultsDirectory, EventsFile))
            .Where(line => line.Length > 0)
            .Select(line => JsonSerializer.Deserialize<BenchEvent>(line, Json)
                ?? throw new InvalidRequestException("An event line is null."))
            .OrderBy(item => item.Repetition)
            .ThenBy(item => item.Sequence),
    ];

    public static void Append(string resultsDirectory, BenchEvent item) => File.AppendAllText(
        Path.Combine(resultsDirectory, EventsFile), JsonSerializer.Serialize(item, Json) + "\n");
}
