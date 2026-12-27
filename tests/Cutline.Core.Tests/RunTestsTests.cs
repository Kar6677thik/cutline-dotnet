using Cutline.Core.Application;
using Cutline.Core.Domain;
using static Cutline.Core.Tests.Graphs;

namespace Cutline.Core.Tests;

public sealed class RunTestsTests
{
    private static readonly RunRequest Request = new("/repo/App.slnx", "/repo", ["--no-build"], TimeSpan.FromMinutes(1));
    private readonly List<string> _calls = [];

    [Fact]
    public async Task Runs_the_command_once_with_the_request_unchanged_and_records_the_report()
    {
        var store = new FakeStore(_calls) { History = new RunHistory([new PastRun("r0", RunOutcome.TestFailure)], 1) };
        var runner = new FakeRunner(_calls, Runs.Evidence(1, Runs.File("1", Runs.Test("A", "A.One", TestOutcome.Failed))));

        RecordedRun run = await ExecuteAsync(runner, new FakeWorkspaces(_calls), store);

        Assert.Equal(["history", "reserve", "run", "evaluate", "save"], _calls);
        Assert.Same(Request, runner.Request);
        Assert.Equal("/cache/r1/results", runner.ResultsDirectory);
        Assert.Equal(RunOutcome.TestFailure, run.Report.Outcome);
        Assert.Same(run.Report, store.Saved);
        Assert.Same(store.History, run.History);
        Assert.Equal(("r1", "/cache/r1/results"), (run.RunId, run.ResultsDirectory));
    }

    [Fact]
    public async Task Diagnostic_time_excludes_the_command()
    {
        var clock = new StepClock();
        var runner = new FakeRunner(_calls, Runs.Evidence(0, Runs.File("1", Runs.Test("A", "A.One")))) { During = () => clock.Advance(500) };
        var store = new FakeStore(_calls) { During = () => clock.Advance(3) };

        RecordedRun run = await ExecuteAsync(runner, new FakeWorkspaces(_calls), store, clock);

        // History, reservation and saving take three seconds each.
        Assert.Equal(TimeSpan.FromSeconds(9), run.DiagnosticTime);
    }

    [Fact]
    public async Task Failed_evaluation_keeps_the_results_and_says_that_completeness_is_unknown()
    {
        RecordedRun run = await ExecuteAsync(
            new FakeRunner(_calls, Runs.Evidence(0, Runs.File("1", Runs.Test("A", "A.One")))),
            new FakeWorkspaces(_calls) { Failure = new EnvironmentFailureException("no SDK") },
            new FakeStore(_calls));

        Assert.Equal(1, run.Report.Count(TestOutcome.Passed));
        Assert.Equal(Completeness.Unknown, run.Report.Completeness);
        Assert.Contains(run.Report.Issues, issue => issue is { Code: RunIssueCode.CompletenessUnknown, Detail: "no SDK" });
    }

    [Fact]
    public async Task Failed_save_is_an_issue_and_not_an_error()
    {
        RecordedRun run = await ExecuteAsync(
            new FakeRunner(_calls, Runs.Evidence(0, Runs.File("1", Runs.Test("A", "A.One")))),
            new FakeWorkspaces(_calls),
            new FakeStore(_calls) { SaveFailure = new EnvironmentFailureException("disk full") });

        Assert.Equal(RunOutcome.Passed, run.Report.Outcome);
        Assert.Equal(new RunIssue(RunIssueCode.HistoryNotSaved, "cache", "disk full"), Assert.Single(run.Report.Issues));
    }

    [Fact]
    public async Task Interrupted_command_is_neither_evaluated_nor_saved()
    {
        var runner = new FakeRunner(_calls, Runs.Evidence(0)) { During = () => throw new OperationCanceledException() };

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => ExecuteAsync(runner, new FakeWorkspaces(_calls), new FakeStore(_calls)));

        Assert.Equal(["history", "reserve", "run"], _calls);
    }

    private static Task<RecordedRun> ExecuteAsync(
        ITestRunner runner, IWorkspaceReader workspaces, IRunStore store, TimeProvider? clock = null) =>
        new RunTests(runner, workspaces, store, new RunEvaluator(StringComparer.Ordinal), clock ?? new StepClock())
            .ExecuteAsync(Request, TestContext.Current.CancellationToken);

    /// <summary>A clock that moves only when told to.</summary>
    private sealed class StepClock : TimeProvider
    {
        private long _seconds;

        public override long TimestampFrequency => 1;

        public void Advance(long seconds) => _seconds += seconds;

        public override long GetTimestamp() => _seconds;
    }

    private sealed class FakeRunner(List<string> calls, RunEvidence evidence) : ITestRunner
    {
        public Action? During { get; init; }

        public RunRequest? Request { get; private set; }

        public string? ResultsDirectory { get; private set; }

        public Task<RunEvidence> RunAsync(RunRequest request, string resultsDirectory, CancellationToken cancellationToken)
        {
            calls.Add("run");
            (Request, ResultsDirectory) = (request, resultsDirectory);
            During?.Invoke();
            return Task.FromResult(evidence);
        }
    }

    private sealed class FakeWorkspaces(List<string> calls) : IWorkspaceReader
    {
        public Exception? Failure { get; init; }

        public Task<WorkspaceSnapshot> ReadAsync(string solutionPath, string repositoryRoot, CancellationToken cancellationToken)
        {
            calls.Add("evaluate");
            return Failure is null
                ? Task.FromResult(Workspace(TestProject("A")))
                : Task.FromException<WorkspaceSnapshot>(Failure);
        }
    }

    private sealed class FakeStore(List<string> calls) : IRunStore
    {
        public RunHistory History { get; init; } = new([], 0);

        public Action? During { get; init; }

        public Exception? SaveFailure { get; init; }

        public RunReport? Saved { get; private set; }

        public RunHistory ReadHistory(string solutionPath)
        {
            calls.Add("history");
            During?.Invoke();
            return History;
        }

        public RunLocation Reserve(string solutionPath)
        {
            calls.Add("reserve");
            During?.Invoke();
            return new RunLocation("r1", "/cache/r1", "/cache/r1/results");
        }

        public void Save(RunLocation location, RunReport report)
        {
            calls.Add("save");
            During?.Invoke();
            Saved = SaveFailure is null ? report : throw SaveFailure;
        }
    }
}
