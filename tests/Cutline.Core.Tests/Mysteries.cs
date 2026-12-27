using Cutline.Core.Domain;

namespace Cutline.Core.Tests;

/// <summary>Builds small exercises. Group "g0" replaces "&lt;0&gt;" in A.cs, and so on.</summary>
internal static class Mysteries
{
    public const string TargetTest = "Shop.CartTests.Ships_free";

    public static readonly AssertionSignature Signature = new(AssertionSignature.SupportedAssertion, "0.00", "5.00");
    public static readonly TargetFailure Target = new(TargetTest, Signature);
    public static readonly TrialResult Pass = new(Verdict.Pass);
    public static readonly TrialResult Fail = new(Verdict.SameFailure);
    public static readonly TrialResult Broken = new(Verdict.Unresolved, UnresolvedReason.BuildError, "does not compile");

    public static Exercise Mystery(int groupCount, int seed = 1) => Mystery(
        seed: seed,
        groups: [.. Enumerable.Range(0, groupCount).Select(position => Group($"g{position}", Edit($"<{position}>")))]);

    public static Exercise Mystery(
        IReadOnlyList<EditGroup> groups,
        IReadOnlyDictionary<string, string>? files = null,
        TargetFailure? target = null,
        string solution = "App.slnx",
        string name = "sample",
        int seed = 1) => new(name, solution, "10.0.401", seed, target ?? Target, groups, files ?? Files);

    public static IReadOnlyDictionary<string, string> Files { get; } = new Dictionary<string, string>
    {
        ["App.slnx"] = "<Solution />",
        ["src/A.cs"] = "a <0> b <1> c <2> d <3> e <4> f <5>",
        ["src/B.cs"] = "twice twice",
    };

    public static EditGroup Group(string id, params SourceEdit[] edits) => new(id, $"Title of {id}", edits);

    public static SourceEdit Edit(string oldText, string newText = "[changed]", string file = "src/A.cs") =>
        new($"edit {oldText}", file, oldText, newText);

    public static EditSet Set(params int[] positions) => EditSet.Of(positions);

    /// <summary>Evidence that the judge turns into the given verdict.</summary>
    public static TrialEvidence EvidenceFor(Verdict verdict) => verdict switch
    {
        Verdict.Pass => Evidence(0, Report(TestOutcome.Passed)),
        Verdict.SameFailure => Evidence(1, Report(TestOutcome.Failed, "Assert.Equal() Failure: Values differ\nExpected: 0.00\nActual:   5.00")),
        _ => Evidence(1),
    };

    public static TrialEvidence Evidence(int? exitStatus, params ReportedTest[] tests) => new(
        exitStatus,
        tests.Length == 0 ? [] : [new ResultFile("r.trx", Guid.Empty, null, tests, [])],
        TimeSpan.FromSeconds(1),
        null);

    public static ReportedTest Report(TestOutcome outcome, string? message = null, string name = TargetTest) =>
        new("1", name, outcome, null, null, null, message);
}
