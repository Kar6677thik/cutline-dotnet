using Cutline.Core.Application;
using Cutline.Core.Domain;

namespace Cutline.Cli.Tests;

/// <summary>Fixed reports in, golden text out.</summary>
public sealed class WhodunitFormatterTests
{
    private static readonly Exercise Exercise = new(
        "sample",
        "App.slnx",
        "10.0.401",
        7,
        new TargetFailure("Shop.CartTests.Ships_free", new AssertionSignature("Assert.Equal", "0.00", "5.00")),
        [Group("basis", "Use the net amount", "1"), Group("label", "Change the label", "2"), Group("limit", "Raise the limit", "3")],
        new Dictionary<string, string> { ["App.slnx"] = "<Solution />", ["A.cs"] = "1 2 3" });

    private static readonly TrialResult Pass = new(Verdict.Pass);
    private static readonly TrialResult Fail = new(Verdict.SameFailure);
    private static readonly TrialResult Broken = new(Verdict.Unresolved, UnresolvedReason.BuildError, "A.cs(1,1): error CS1002: ; expected");

    [Fact]
    public Task Solved_exercise_matches_its_golden_files() => AssertGoldensAsync(
        "whodunit-solved",
        EditSet.Of([0, 2]),
        edits => edits.Contains(0) && edits.Contains(2) ? Fail : edits.Contains(1) ? Pass with { OtherFailures = 1 } : Pass);

    [Fact]
    public Task Blocked_exercise_matches_its_golden_files() => AssertGoldensAsync(
        "whodunit-blocked",
        null,
        edits => edits == EditSet.Of([1]) || edits == EditSet.Of([0, 1]) ? Broken : edits.Contains(0) && edits.Contains(2) ? Fail : Pass);

    [Fact]
    public async Task Failed_precondition_is_explained()
    {
        WhodunitReport report = await SolveAsync(EditSet.Of([0]), _ => Broken);

        string text = new TextFormatter(useColor: false).FormatWhodunit(report);

        Assert.Contains("conclusion: not-reproduced, the baseline must pass", text, StringComparison.Ordinal);
        Assert.Contains("- {no edits}: unresolved, build-error (A.cs(1,1): error CS1002: ; expected)", text, StringComparison.Ordinal);
        Assert.Contains("guess: {basis}, cannot be judged", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Progress_is_one_line()
    {
        WhodunitReport report = await SolveAsync(null, _ => Broken);

        Assert.Equal(
            "trial 1, precondition: {no edits}: unresolved, build-error (A.cs(1,1): error CS1002: ; expected) in 1.50 s",
            TextFormatter.FormatProgress(report.Exercise, report.Trials[0]));
    }

    [Fact]
    public async Task Guess_is_taken_from_the_command_line_or_the_terminal_and_never_forced()
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        using var messages = new StringWriter();

        Assert.Equal(EditSet.Of([1]), await new GuessSource(["label"], true, TextReader.Null, messages).AskAsync(Exercise, cancellationToken));
        Assert.Null(await new GuessSource(null, false, new StringReader("label\n"), messages).AskAsync(Exercise, cancellationToken));
        Assert.Empty(messages.ToString());

        Assert.Equal(EditSet.Of([0, 2]), await new GuessSource(null, true, new StringReader("nobody\n limit , basis\n"), messages).AskAsync(Exercise, cancellationToken));
        Assert.Contains("basis: Use the net amount", messages.ToString(), StringComparison.Ordinal);
        Assert.Contains("Unknown edit group 'nobody'", messages.ToString(), StringComparison.Ordinal);

        Assert.Null(await new GuessSource(null, true, new StringReader("\n"), messages).AskAsync(Exercise, cancellationToken));
        Assert.Null(await new GuessSource(null, true, TextReader.Null, messages).AskAsync(Exercise, cancellationToken));
    }

    private static EditGroup Group(string id, string title, string text) => new(id, title, [new SourceEdit($"{id} edit", "A.cs", text, "x")]);

    private static async Task AssertGoldensAsync(string name, EditSet? guess, Func<EditSet, TrialResult> truth)
    {
        WhodunitReport report = await SolveAsync(guess, truth);
        Assert.Equal(Golden(name + ".txt"), new TextFormatter(useColor: false).FormatWhodunit(report));
        Assert.Equal(Golden(name + ".json"), JsonWhodunitFormatter.Format(report));
    }

    /// <summary>Uses the real search, so that the goldens cannot show a report that it would never produce.</summary>
    private static async Task<WhodunitReport> SolveAsync(EditSet? guess, Func<EditSet, TrialResult> truth)
    {
        WhodunitReport report = await new SolveExercise(
                new FixedExercise(),
                new GuessSource(guess is { } set ? Exercise.NamesOf(set) : null, false, TextReader.Null, TextWriter.Null),
                new FixedRunner(truth),
                (_, _) => { },
                TimeProvider.System)
            .ExecuteAsync(new WhodunitRequest("/fixture", TimeSpan.FromMinutes(1)), TestContext.Current.CancellationToken);
        return report with
        {
            StartedAt = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero),
            WallTime = TimeSpan.FromSeconds(1.5 * report.Trials.Count),
        };
    }

    private static string Golden(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Goldens", name));

    private sealed class FixedExercise : IExerciseSource
    {
        public Exercise Read(string fixtureDirectory) => Exercise;

        public string Fingerprint(string fixtureDirectory) => "same";
    }

    private sealed class FixedRunner(Func<EditSet, TrialResult> truth) : ITrialRunner
    {
        public Task<TrialEvidence> RunAsync(Exercise exercise, EditSet edits, TimeSpan limit, CancellationToken cancellationToken)
        {
            TrialResult result = truth(edits);
            (int exitStatus, ReportedTest[] tests) = result.Verdict switch
            {
                Verdict.Pass => (result.OtherFailures > 0 ? 1 : 0, new[] { Test(exercise.Target.Test, TestOutcome.Passed, null) }),
                Verdict.SameFailure => (1, [Test(exercise.Target.Test, TestOutcome.Failed, "Assert.Equal() Failure: Values differ\nExpected: 0.00\nActual:   5.00")]),
                _ => (1, []),
            };
            if (result.OtherFailures > 0)
            {
                tests = [.. tests, Test("Shop.CartTests.Other", TestOutcome.Failed, "boom")];
            }

            ResultFile[] files = tests.Length == 0 ? [] : [new ResultFile("r.trx", null, null, tests, [])];
            return Task.FromResult(new TrialEvidence(exitStatus, files, TimeSpan.FromSeconds(1.5), result.Detail));
        }

        private static ReportedTest Test(string name, TestOutcome outcome, string? message) => new("1", name, outcome, null, null, null, message);
    }
}
