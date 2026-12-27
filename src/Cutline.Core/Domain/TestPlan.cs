namespace Cutline.Core.Domain;

public enum PlanMode
{
    /// <summary>Order follows reference distance.</summary>
    Evidence,

    /// <summary>The graph cannot support a ranking, so order is by path and claims nothing.</summary>
    FullFallback,
}

public enum ChangeRelation
{
    /// <summary>The project itself has a changed input.</summary>
    Changed,

    /// <summary>The project references a changed project.</summary>
    Direct,

    /// <summary>The project reaches a changed project through others.</summary>
    Transitive,

    /// <summary>No declared path exists. Not a claim that the project is unaffected.</summary>
    NoKnownPath,

    /// <summary>No path was found, and some input or graph fact is unexplained.</summary>
    Unknown,
}

/// <param name="Relation">How the project relates to the nearest change.</param>
/// <param name="Evidence">The path that supports the relation, if there is one.</param>
/// <param name="ChangedInputs">The changed files owned by the last project on the path.</param>
public sealed record ChangeImpact(
    ChangeRelation Relation,
    ReferenceEvidence? Evidence,
    IReadOnlyList<ChangedFile> ChangedInputs);

public sealed record PlannedTest(int Order, string Project, ChangeImpact Impact);

/// <summary>A program under a test folder that <c>dotnet test</c> does not run.</summary>
public sealed record StandaloneProgram(string Project, ChangeImpact Impact);

public sealed record TestPlan(
    string Solution,
    string BaseCommit,
    PlanMode Mode,
    IReadOnlyList<PlanIssue> FallbackReasons,
    IReadOnlyList<ClassifiedInput> ChangedInputs,
    IReadOnlyList<PlannedTest> Tests,
    IReadOnlyList<StandaloneProgram> OutsideTestScope,
    IReadOnlyList<UnknownProject> UnknownProjects)
{
    public IEnumerable<ClassifiedInput> UnknownInputs =>
        ChangedInputs.Where(input => input.Mapping == InputMapping.Unknown);
}
