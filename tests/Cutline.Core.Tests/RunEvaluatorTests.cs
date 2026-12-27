using Cutline.Core.Domain;
using static Cutline.Core.Tests.Graphs;
using static Cutline.Core.Tests.Runs;

namespace Cutline.Core.Tests;

public sealed class RunEvaluatorTests
{
    private static readonly RunEvaluator Evaluator = new(StringComparer.Ordinal);

    [Fact]
    public void Passing_run_is_complete_and_sorted_by_project()
    {
        RunReport report = Evaluator.Evaluate(
            Evidence(0, File("1", Test("B", "B.Two"), Test("B", "B.One")), File("2", Test("A", "A.One"))),
            Declared("A", "B"));

        Assert.Equal(RunOutcome.Passed, report.Outcome);
        Assert.Equal(Completeness.Complete, report.Completeness);
        Assert.Equal((2, 2), (report.DeclaredProjects, report.ReportedProjects));
        Assert.Empty(report.Issues);
        Assert.Equal([TestPath("A"), TestPath("B")], report.Suites.Select(suite => suite.Project));
        Assert.Equal(["B.One", "B.Two"], report.Suites[1].Tests.Select(test => test.Name));
        Assert.Equal(3, report.Count(TestOutcome.Passed));
    }

    [Fact]
    public void Failed_test_is_a_test_failure_and_its_log_entry_is_not_a_runner_error()
    {
        ResultFile file = File("1", Test("A", "A.One", TestOutcome.Failed)) with { Errors = ["[xUnit.net 00:00:00.66]     A.One [FAIL]"] };

        RunReport report = Evaluator.Evaluate(Evidence(1, file), Declared("A"));

        Assert.Equal(RunOutcome.TestFailure, report.Outcome);
        Assert.Equal(1, report.ExitStatus);
        Assert.Empty(report.Issues);
    }

    [Fact]
    public void Failed_command_with_a_silent_project_is_a_runner_error()
    {
        RunReport report = Evaluator.Evaluate(Evidence(1, File("1", Test("A", "A.One"))), Declared("A", "B"));

        Assert.Equal(RunOutcome.RunnerError, report.Outcome);
        Assert.Equal(Completeness.Incomplete, report.Completeness);
        RunIssue issue = Assert.Single(report.Issues);
        Assert.Equal((RunIssueCode.MissingResults, TestPath("B")), (issue.Code, issue.Subject));
    }

    [Fact]
    public void Failed_test_next_to_a_silent_project_is_both()
    {
        RunReport report = Evaluator.Evaluate(
            Evidence(1, File("1", Test("A", "A.One", TestOutcome.Failed))), Declared("A", "B"));

        Assert.Equal(RunOutcome.TestFailureAndRunnerError, report.Outcome);
    }

    [Fact]
    public void Crash_after_some_results_is_a_runner_error()
    {
        ResultFile file = File("1", Test("A", "A.One")) with { Errors = ["Test process crashed"] };

        RunReport report = Evaluator.Evaluate(Evidence(1, file), Declared("A"));

        Assert.Equal(RunOutcome.RunnerError, report.Outcome);
        Assert.Equal(new RunIssue(RunIssueCode.RunnerReportedError, TestPath("A"), "Test process crashed"), Assert.Single(report.Issues));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    [InlineData(134)]
    public void Failed_command_without_any_explanation_is_a_runner_error(int exitStatus)
    {
        RunReport report = Evaluator.Evaluate(Evidence(exitStatus, File("1", Test("A", "A.One"))), Declared("A"));

        Assert.Equal(RunOutcome.RunnerError, report.Outcome);
        Assert.Equal(exitStatus, report.ExitStatus);
        Assert.Equal(RunIssueCode.UnexplainedExitStatus, Assert.Single(report.Issues).Code);
    }

    [Fact]
    public void Zero_exit_status_does_not_hide_missing_or_contradicting_results()
    {
        RunReport missing = Evaluator.Evaluate(Evidence(0, File("1", Test("A", "A.One"))), Declared("A", "B"));
        RunReport failed = Evaluator.Evaluate(Evidence(0, File("1", Test("A", "A.One", TestOutcome.Failed))), Declared("A"));
        RunReport empty = Evaluator.Evaluate(Evidence(0), Declared());

        Assert.All([missing, failed, empty], report => Assert.Equal(RunOutcome.Unconfirmed, report.Outcome));
        Assert.All([missing, failed, empty], report => Assert.Equal(0, report.ExitStatus));
        Assert.Contains(failed.Issues, issue => issue.Code == RunIssueCode.ContradictoryExitStatus);
        Assert.Contains(empty.Issues, issue => issue.Code == RunIssueCode.ContradictoryExitStatus);
    }

    [Fact]
    public void Unreadable_and_empty_files_stay_visible()
    {
        RunReport report = Evaluator.Evaluate(
            Evidence(1, new ResultFile("broken.trx", null, null, [], [], "truncated"), File("empty.trx")), Declared("A"));

        Assert.Equal(
            [RunIssueCode.MissingResults, RunIssueCode.UnreadableResults, RunIssueCode.UnattributedResults],
            report.Issues.Select(issue => issue.Code));
        Assert.Empty(report.Suites);
    }

    [Fact]
    public void Uncertain_project_list_makes_completeness_unknown_not_complete()
    {
        RunReport report = Evaluator.Evaluate(
            Evidence(0, File("1", Test("A", "A.One"))), Declared("A") with { Uncertainty = "evaluation failed" });

        Assert.Equal(RunOutcome.Passed, report.Outcome);
        Assert.Equal(Completeness.Unknown, report.Completeness);
        Assert.Equal(RunIssueCode.CompletenessUnknown, Assert.Single(report.Issues).Code);
    }

    [Fact]
    public void Assemblies_are_attributed_by_nearest_folder_then_by_unique_name()
    {
        string[] projects = ["tests/A/A.csproj", "tests/A/Nested/N.csproj", "tests/A.Tests/A.Tests.csproj", "one/Same.csproj", "two/Same.csproj"];
        ReportedTest In(string assembly) => Test("A", "T") with { Assembly = assembly };

        RunReport report = Evaluator.Evaluate(
            Evidence(
                0,
                File("1", In("tests/A/Nested/bin/N.dll")),
                File("2", In("tests/A.Tests/bin/A.Tests.dll")),
                File("3", In("artifacts/bin/A/A.dll")),
                File("4", In("artifacts/bin/Same/Same.dll"))),
            new DeclaredTestProjects(projects, null));

        Assert.Equal(
            ["artifacts/bin/Same/Same.dll", "tests/A.Tests/A.Tests.csproj", "tests/A/A.csproj", "tests/A/Nested/N.csproj"],
            report.Suites.Select(suite => suite.Project));
        Assert.Equal(3, report.ReportedProjects);
        Assert.Contains(report.Issues, issue => issue is { Code: RunIssueCode.UnattributedResults, Subject: "artifacts/bin/Same/Same.dll" });
    }

    [Fact]
    public void Two_target_frameworks_are_two_suites_of_one_project()
    {
        ReportedTest old = Test("A", "A.One") with { Assembly = "tests/A/bin/Debug/net9.0/A.dll" };

        RunReport report = Evaluator.Evaluate(Evidence(0, File("1", Test("A", "A.One")), File("2", old)), Declared("A"));

        Assert.Equal((2, 1), (report.Suites.Count, report.ReportedProjects));
        Assert.Equal(["tests/A/bin/Debug/net10.0/A.dll", "tests/A/bin/Debug/net9.0/A.dll"], report.Suites.Select(suite => suite.Tests[0].Assembly));
    }

    [Fact]
    public void Timing_is_kept_only_with_identity_and_plausible_times()
    {
        ReportedTest inside = Test("A", "A.One", interval: Span(11, 12));
        ResultFile good = File("1", inside, Test("A", "A.Two", interval: Span(30, 31)));

        SuiteRun kept = Assert.Single(Evaluator.Evaluate(Evidence(0, good), Declared("A")).Suites);

        Assert.Equal(Span(10, 20), kept.Timing);
        Assert.Equal([Span(11, 12), null], kept.Tests.Select(test => test.Interval));

        foreach (ResultFile bad in new[]
        {
            good with { RunId = null },
            good with { Interval = null },
            good with { Interval = Span(-50, 20) },
            good with { Interval = Span(10, 150) },
        })
        {
            RunReport report = Evaluator.Evaluate(Evidence(0, bad), Declared("A"));

            Assert.Equal(RunOutcome.Passed, report.Outcome);
            Assert.Null(Assert.Single(report.Suites).Timing);
            Assert.All(report.Suites[0].Tests, test => Assert.Null(test.Interval));
            Assert.Equal(RunIssueCode.TimingUnavailable, Assert.Single(report.Issues).Code);
        }
    }

    [Fact]
    public void Shared_run_identity_drops_the_timing_of_every_file_that_has_it()
    {
        ResultFile first = File("1", Test("A", "A.One"));

        RunReport report = Evaluator.Evaluate(
            Evidence(0, first, File("2", Test("B", "B.One")) with { RunId = first.RunId }), Declared("A", "B"));

        Assert.All(report.Suites, suite => Assert.Null(suite.Timing));
    }

    [Fact]
    public void File_order_does_not_change_the_report()
    {
        ResultFile[] files = [File("1", Test("B", "B.One")), File("2", Test("A", "A.One")), File("3", Test("C", "C.One", TestOutcome.Failed))];

        RunReport forwards = Evaluator.Evaluate(Evidence(1, files), Declared("A", "B", "C"));
        RunReport backwards = Evaluator.Evaluate(Evidence(1, [.. files.Reverse()]), Declared("A", "B", "C"));

        Assert.Equal(forwards.Suites.Select(suite => suite.RunId), backwards.Suites.Select(suite => suite.RunId));
    }

    [Fact]
    public void Declared_projects_come_from_the_solution_and_keep_their_doubts()
    {
        DeclaredTestProjects declared = DeclaredTestProjects.From(Workspace(
            TestProject("A"),
            TestProject("Outside") with { InSolution = false },
            Library("Lib"),
            TestProject("New") with { Declaration = TestDeclaration.Undetermined }) with
        {
            UnknownProjects = [new UnknownProject("src/Broken.csproj", "evaluation failed")],
        });

        Assert.Equal([TestPath("A")], declared.Projects);
        Assert.Equal($"projects of unknown role: src/Broken.csproj, {TestPath("New")}", declared.Uncertainty);
        Assert.Null(DeclaredTestProjects.From(Workspace(TestProject("A"))).Uncertainty);
    }

    [Fact]
    public void Interval_needs_both_ends_in_order()
    {
        Assert.Null(TimeInterval.Create(null, Zero));
        Assert.Null(TimeInterval.Create(Zero, null));
        Assert.Null(TimeInterval.Create(Zero.AddTicks(1), Zero));
        Assert.Equal(TimeSpan.Zero, TimeInterval.Create(Zero, Zero)!.Length);
    }
}
