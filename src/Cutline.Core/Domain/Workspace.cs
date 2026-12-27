namespace Cutline.Core.Domain;

/// <summary>What evaluation says about a project being a test project. Its folder is never a signal.</summary>
public enum TestDeclaration
{
    NotDeclared,
    Declared,

    /// <summary>Package-provided properties are missing, usually because the solution is not restored.</summary>
    Undetermined,
}

/// <summary>Evaluated facts about one project, merged over its target frameworks. All paths are repository-relative.</summary>
/// <param name="Path">Project file.</param>
/// <param name="Declaration">Whether the project declares itself a test project.</param>
/// <param name="IsExecutable">Whether the project builds a program.</param>
/// <param name="InSolution">False for projects reached only through references.</param>
/// <param name="References">Declared project references, without transitive ones.</param>
/// <param name="Inputs">Files the project's evaluated items name.</param>
public sealed record ProjectFacts(
    string Path,
    TestDeclaration Declaration,
    bool IsExecutable,
    bool InSolution,
    IReadOnlyCollection<string> References,
    IReadOnlyCollection<string> Inputs);

public enum PlanIssueCode
{
    SharedBuildSettingChanged,
    LockfileChanged,
    SolutionChanged,
    ConditionalReference,
    ConditionalImport,
    ExternalReference,
    GraphEvaluationFailed,
    ProjectEvaluationFailed,
}

/// <summary>A reason the graph cannot support a ranking.</summary>
public sealed record PlanIssue(PlanIssueCode Code, string Subject, string Detail);

/// <summary>A solution project whose role could not be established.</summary>
public sealed record UnknownProject(string Path, string Reason);

/// <param name="SolutionPath">Repository-relative solution file.</param>
/// <param name="Projects">Every project that could be evaluated.</param>
/// <param name="SharedImports">Repository files imported by at least one project.</param>
/// <param name="UnknownProjects">Solution projects that could not be evaluated.</param>
/// <param name="Issues">Graph problems found while reading, independent of what changed.</param>
public sealed record WorkspaceSnapshot(
    string SolutionPath,
    IReadOnlyList<ProjectFacts> Projects,
    IReadOnlyCollection<string> SharedImports,
    IReadOnlyList<UnknownProject> UnknownProjects,
    IReadOnlyList<PlanIssue> Issues);
