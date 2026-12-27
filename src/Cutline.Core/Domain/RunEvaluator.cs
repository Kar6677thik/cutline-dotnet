namespace Cutline.Core.Domain;

/// <summary>
/// Turns raw run evidence into a report. A failed command is a test failure only when a result file says so;
/// everything the evidence cannot explain stays visible as an issue. See ADR-0003.
/// </summary>
public sealed class RunEvaluator(StringComparer pathComparer)
{
    // Result files are stamped by other processes with coarser clocks than the one that measures the window.
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromSeconds(1);

    public RunReport Evaluate(RunEvidence evidence, DeclaredTestProjects declared)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        ArgumentNullException.ThrowIfNull(declared);

        var issues = new List<RunIssue>();
        var attribution = new ProjectAttribution(declared.Projects, pathComparer);
        HashSet<Guid> repeatedIds =
        [
            .. evidence.Files.Select(file => file.RunId).OfType<Guid>().GroupBy(id => id)
                .Where(group => group.Count() > 1).Select(group => group.Key),
        ];

        var suites = new List<SuiteRun>();
        var reported = new HashSet<string>(pathComparer);
        foreach (ResultFile file in evidence.Files.OrderBy(file => file.Name, StringComparer.Ordinal))
        {
            if (file.Problem is not null)
            {
                issues.Add(new RunIssue(RunIssueCode.UnreadableResults, file.Name, file.Problem));
                continue;
            }

            string? assembly = file.Tests.Select(test => test.Assembly).FirstOrDefault(path => path is not null);
            string? project = assembly is null ? null : attribution.Find(assembly);
            string subject = project ?? assembly ?? file.Name;
            issues.AddRange(UnexplainedErrors(file).Select(error => new RunIssue(RunIssueCode.RunnerReportedError, subject, error)));
            if (project is null)
            {
                issues.Add(new RunIssue(
                    RunIssueCode.UnattributedResults,
                    subject,
                    file.Tests.Count == 0 ? "the result file holds no test" : "no declared test project matches the test assembly"));
            }
            else
            {
                reported.Add(project);
            }

            if (file.Tests.Count > 0)
            {
                suites.Add(CreateSuite(file, subject, evidence.Window, repeatedIds, issues));
            }
        }

        string[] missing = [.. declared.Projects.Where(project => !reported.Contains(project))];
        issues.AddRange(missing.Select(project => new RunIssue(
            RunIssueCode.MissingResults,
            project,
            "no test result; it may not have built, its test host may have stopped, or it holds no test")));
        if (declared.Uncertainty is not null)
        {
            issues.Add(new RunIssue(RunIssueCode.CompletenessUnknown, "solution", declared.Uncertainty));
        }

        RunOutcome outcome = Classify(evidence.ExitStatus, suites, issues);
        return new RunReport(
            evidence.Command,
            evidence.ExitStatus,
            outcome,
            evidence.Window,
            missing.Length > 0 ? Completeness.Incomplete
                : declared.Uncertainty is not null ? Completeness.Unknown
                : Completeness.Complete,
            declared.Projects.Count,
            reported.Count,
            [
                .. suites
                    .OrderBy(suite => suite.Project, StringComparer.Ordinal)
                    .ThenBy(suite => suite.Tests[0].Assembly, StringComparer.Ordinal),
            ],
            [
                .. issues.Distinct()
                    .OrderBy(issue => issue.Code)
                    .ThenBy(issue => issue.Subject, StringComparer.Ordinal)
                    .ThenBy(issue => issue.Detail, StringComparer.Ordinal),
            ]);
    }

    private static RunOutcome Classify(int exitStatus, List<SuiteRun> suites, List<RunIssue> issues)
    {
        bool testsFailed = suites.Any(suite => suite.Count(TestOutcome.Failed) > 0);
        bool runnerTrouble = issues.Any(issue => issue.Code
            is RunIssueCode.MissingResults or RunIssueCode.RunnerReportedError or RunIssueCode.UnreadableResults);

        if (exitStatus == 0)
        {
            if (testsFailed || suites.Count == 0)
            {
                issues.Add(new RunIssue(
                    RunIssueCode.ContradictoryExitStatus,
                    "exit status 0",
                    testsFailed ? "the results contain failed tests" : "no test was reported"));
                return RunOutcome.Unconfirmed;
            }

            return runnerTrouble ? RunOutcome.Unconfirmed : RunOutcome.Passed;
        }

        if (testsFailed)
        {
            return runnerTrouble ? RunOutcome.TestFailureAndRunnerError : RunOutcome.TestFailure;
        }

        if (!runnerTrouble)
        {
            issues.Add(new RunIssue(
                RunIssueCode.UnexplainedExitStatus,
                $"exit status {exitStatus}",
                "no failed test and no runner error was reported; see the command output"));
        }

        return RunOutcome.RunnerError;
    }

    // Test adapters also log every failed test as a run-level error. Those are explained by the result itself.
    private static IEnumerable<string> UnexplainedErrors(ResultFile file) => file.Errors.Where(error => !file.Tests.Any(
        test => test.Outcome == TestOutcome.Failed && error.Contains(test.Name, StringComparison.Ordinal)));

    private static SuiteRun CreateSuite(
        ResultFile file,
        string project,
        TimeInterval window,
        HashSet<Guid> repeatedIds,
        List<RunIssue> issues)
    {
        string? problem = file switch
        {
            { RunId: null } => "the result file has no usable run identity",
            { RunId: { } id } when repeatedIds.Contains(id) => "several result files share one run identity",
            { Interval: null } => "start or finish time is missing or contradictory",
            { Interval: { } interval } when !window.Contains(interval, ClockTolerance) => "the reported times lie outside this run",
            _ => null,
        };
        TimeInterval? timing = problem is null ? file.Interval : null;
        if (problem is not null)
        {
            issues.Add(new RunIssue(RunIssueCode.TimingUnavailable, project, problem));
        }

        return new SuiteRun(
            project,
            file.RunId,
            timing,
            [
                .. file.Tests
                    .Select(test => test.Interval is { } interval && timing?.Contains(interval, ClockTolerance) == true
                        ? test
                        : test with { Interval = null })
                    .OrderBy(test => test.Name, StringComparer.Ordinal)
                    .ThenBy(test => test.Id, StringComparer.Ordinal),
            ]);
    }

    /// <summary>Finds the project a test assembly belongs to: by folder, or by name when output goes elsewhere.</summary>
    private sealed class ProjectAttribution(IReadOnlyList<string> projects, StringComparer pathComparer)
    {
        public string? Find(string assembly)
        {
            string? byFolder = projects
                .Where(project => IsInside(assembly, FolderOf(project)))
                .MaxBy(project => FolderOf(project).Length);
            if (byFolder is not null)
            {
                return byFolder;
            }

            string name = Path.GetFileNameWithoutExtension(assembly);
            string[] byName = [.. projects.Where(project => pathComparer.Equals(Path.GetFileNameWithoutExtension(project), name))];
            return byName.Length == 1 ? byName[0] : null;
        }

        private bool IsInside(string path, string folder) =>
            folder.Length > 0 && path.Length > folder.Length && pathComparer.Equals(path[..folder.Length], folder);

        // With the trailing slash, so that "tests/Api" does not claim "tests/Api.Tests/...".
        private static string FolderOf(string project) => project[..(project.LastIndexOf('/') + 1)];
    }
}
