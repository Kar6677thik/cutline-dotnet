namespace Cutline.Core.Domain;

/// <summary>What the evidence supports. The exit status is reported next to it and never replaced by it.</summary>
public enum RunOutcome
{
    /// <summary>Zero exit status, and the results agree.</summary>
    Passed,

    /// <summary>Tests failed, and nothing else is known to have gone wrong.</summary>
    TestFailure,

    /// <summary>The command failed without a failed test: build, restore, discovery or test host.</summary>
    RunnerError,

    /// <summary>Tests failed, and something else went wrong as well, so the failure list may be incomplete.</summary>
    TestFailureAndRunnerError,

    /// <summary>Zero exit status, but the results are missing or contradict it.</summary>
    Unconfirmed,
}

/// <summary>Whether every declared test project reported results.</summary>
public enum Completeness
{
    Complete,
    Incomplete,
    Unknown,
}

public enum RunIssueCode
{
    /// <summary>A declared test project has no attributable result.</summary>
    MissingResults,

    /// <summary>The test platform reported an error that is not a failed test.</summary>
    RunnerReportedError,

    /// <summary>A result file could not be read.</summary>
    UnreadableResults,

    /// <summary>The command failed and no result explains why.</summary>
    UnexplainedExitStatus,

    /// <summary>Zero exit status in spite of failed tests or without any test.</summary>
    ContradictoryExitStatus,

    /// <summary>A result file names no declared test project.</summary>
    UnattributedResults,

    /// <summary>The list of declared test projects itself is uncertain.</summary>
    CompletenessUnknown,

    /// <summary>Timing was dropped because its identity or timestamps cannot be trusted.</summary>
    TimingUnavailable,

    /// <summary>The run could not be added to the local history.</summary>
    HistoryNotSaved,
}

public sealed record RunIssue(RunIssueCode Code, string Subject, string Detail);

/// <summary>One result file attributed to its project.</summary>
/// <param name="Project">Project path, or the assembly path when no declared project matches.</param>
/// <param name="RunId">Identity of the test-platform run, if it has a usable one.</param>
/// <param name="Timing">When the suite ran; null when the evidence was not good enough to keep.</param>
/// <param name="Tests">Results ordered by name. A test keeps its interval only when the suite keeps its timing.</param>
public sealed record SuiteRun(string Project, Guid? RunId, TimeInterval? Timing, IReadOnlyList<ReportedTest> Tests)
{
    public int Count(TestOutcome outcome) => Tests.Count(test => test.Outcome == outcome);
}

/// <param name="Command">The exact command, program first.</param>
/// <param name="ExitStatus">Exit status of the command, unchanged.</param>
/// <param name="Outcome">What the evidence supports.</param>
/// <param name="Window">When the command ran.</param>
/// <param name="Completeness">Whether every declared test project reported.</param>
/// <param name="DeclaredProjects">Number of declared test projects known.</param>
/// <param name="ReportedProjects">How many of them reported at least one test.</param>
/// <param name="Suites">Ordered by project path, which says nothing about the order they ran in.</param>
/// <param name="Issues">Everything that weakens the evidence.</param>
public sealed record RunReport(
    IReadOnlyList<string> Command,
    int ExitStatus,
    RunOutcome Outcome,
    TimeInterval Window,
    Completeness Completeness,
    int DeclaredProjects,
    int ReportedProjects,
    IReadOnlyList<SuiteRun> Suites,
    IReadOnlyList<RunIssue> Issues)
{
    public int Count(TestOutcome outcome) => Suites.Sum(suite => suite.Count(outcome));
}
