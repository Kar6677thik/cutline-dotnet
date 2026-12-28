namespace Cutline.Core.Domain;

public enum TestOutcome
{
    Passed,
    Failed,
    Skipped,

    /// <summary>The runner reported something this version does not recognize.</summary>
    Unknown,
}

/// <param name="Id">Test identity assigned by the test platform.</param>
/// <param name="Name">Fully qualified display name, with theory arguments.</param>
/// <param name="Outcome">What the runner reported.</param>
/// <param name="Assembly">Test assembly relative to the target folder, if reported.</param>
/// <param name="Duration">Time the test itself took, if reported.</param>
/// <param name="Interval">When it ran, if reported.</param>
/// <param name="FailureMessage">Message of a failed test with its line breaks, if reported.</param>
public sealed record ReportedTest(
    string Id,
    string Name,
    TestOutcome Outcome,
    string? Assembly,
    TimeSpan? Duration,
    TimeInterval? Interval,
    string? FailureMessage = null);

/// <summary>One result file as the runner wrote it. <c>dotnet test</c> writes one per project and target framework.</summary>
/// <param name="Name">File name, used only to point the user at it.</param>
/// <param name="RunId">Identity of the test-platform run; null when missing or malformed.</param>
/// <param name="Interval">When that run started and finished, if reported.</param>
/// <param name="Tests">Results in file order, which is not chronological.</param>
/// <param name="Errors">Run-level error messages.</param>
/// <param name="Problem">Why the file could not be read, or null.</param>
public sealed record ResultFile(
    string Name,
    Guid? RunId,
    TimeInterval? Interval,
    IReadOnlyList<ReportedTest> Tests,
    IReadOnlyList<string> Errors,
    string? Problem = null)
{
    /// <summary>Run-level errors that no failed test explains. Test adapters also log every failed test as such an error.</summary>
    public IEnumerable<string> UnexplainedErrors => Errors.Where(error => !Tests.Any(
        test => test.Outcome == TestOutcome.Failed && error.Contains(test.Name, StringComparison.Ordinal)));
}

/// <param name="Command">The exact command, program first.</param>
/// <param name="ExitStatus">Exit status of the command, unchanged.</param>
/// <param name="Window">When the command ran.</param>
/// <param name="Files">Every result file it wrote.</param>
public sealed record RunEvidence(
    IReadOnlyList<string> Command,
    int ExitStatus,
    TimeInterval Window,
    IReadOnlyList<ResultFile> Files);

/// <summary>What the solution says should report results.</summary>
/// <param name="Projects">Declared test projects.</param>
/// <param name="Uncertainty">Why there may be more of them, or null when the list is known to be complete.</param>
public sealed record DeclaredTestProjects(IReadOnlyList<string> Projects, string? Uncertainty)
{
    public static DeclaredTestProjects From(WorkspaceSnapshot workspace)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ProjectFacts[] own = [.. workspace.Projects.Where(project => project.InSolution)];
        string[] unknown =
        [
            .. workspace.UnknownProjects.Select(project => project.Path)
                .Concat(own.Where(project => project.Declaration == TestDeclaration.Undetermined).Select(project => project.Path))
                .Order(StringComparer.Ordinal),
        ];
        return new DeclaredTestProjects(
            [.. own.Where(project => project.Declaration == TestDeclaration.Declared).Select(project => project.Path)],
            unknown.Length == 0 ? null : $"projects of unknown role: {string.Join(", ", unknown)}");
    }
}
