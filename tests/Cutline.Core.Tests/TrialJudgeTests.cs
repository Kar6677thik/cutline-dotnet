using Cutline.Core.Domain;
using static Cutline.Core.Tests.Mysteries;

namespace Cutline.Core.Tests;

public sealed class TrialJudgeTests
{
    private const string TargetMessage = "Assert.Equal() Failure: Values differ\nExpected: 0.00\nActual:   5.00";
    private static readonly ReportedTest OtherFailure = Report(TestOutcome.Failed, "boom", "Shop.CartTests.Other");
    private static readonly ReportedTest Failing = Report(TestOutcome.Failed, TargetMessage);
    private static readonly ReportedTest Passing = Report(TestOutcome.Passed);

    [Fact]
    public void Matching_test_and_signature_is_the_same_failure() =>
        Assert.Equal(new TrialResult(Verdict.SameFailure), Judge(Evidence(1, Failing)));

    [Fact]
    public void Failure_of_another_test_does_not_change_the_verdict_of_the_target()
    {
        Assert.Equal(new TrialResult(Verdict.Pass, OtherFailures: 1), Judge(Evidence(1, Passing, OtherFailure)));
        Assert.Equal(new TrialResult(Verdict.SameFailure, OtherFailures: 1), Judge(Evidence(1, OtherFailure, Failing)));
    }

    [Fact]
    public void Another_test_with_the_same_message_is_not_the_target_failure() =>
        AssertUnresolved(UnresolvedReason.MissingTest, Evidence(1, Report(TestOutcome.Failed, TargetMessage, "Shop.CartTests.Other")));

    [Theory]
    [InlineData("Assert.Equal() Failure: Values differ\nExpected: 0.00\nActual:   6.00")]
    [InlineData("System.NullReferenceException : Object reference not set")]
    [InlineData(null)]
    public void Other_failure_of_the_target_is_a_different_failure(string? message) =>
        AssertUnresolved(UnresolvedReason.DifferentFailure, Evidence(1, Report(TestOutcome.Failed, message)));

    [Fact]
    public void Missing_results_are_told_apart()
    {
        AssertUnresolved(UnresolvedReason.Timeout, Evidence(null, Passing));
        AssertUnresolved(UnresolvedReason.BuildError, Evidence(1));
        AssertUnresolved(UnresolvedReason.MissingTest, Evidence(0));
        AssertUnresolved(UnresolvedReason.MissingTest, Evidence(1, OtherFailure));
        AssertUnresolved(UnresolvedReason.MissingTest, Evidence(0, Report(TestOutcome.Skipped)));
        AssertUnresolved(UnresolvedReason.MissingTest, Evidence(0, Report(TestOutcome.Unknown)));
    }

    [Fact]
    public void Contradictions_are_never_a_verdict()
    {
        AssertUnresolved(UnresolvedReason.ConflictingResults, Evidence(0, Failing));
        AssertUnresolved(UnresolvedReason.ConflictingResults, Evidence(0, Passing, OtherFailure));
        AssertUnresolved(UnresolvedReason.ConflictingResults, Evidence(1, Passing, Failing));
        AssertUnresolved(UnresolvedReason.RunnerError, Evidence(1, Passing));
    }

    [Fact]
    public void Platform_errors_and_unreadable_files_are_runner_errors()
    {
        TrialEvidence evidence = Evidence(1, Failing);
        AssertUnresolved(UnresolvedReason.RunnerError, evidence with { Files = [evidence.Files[0] with { Errors = ["host crashed"] }] });
        AssertUnresolved(UnresolvedReason.RunnerError, evidence with { Files = [.. evidence.Files, new ResultFile("x.trx", null, null, [], [], "not XML")] });

        // The platform repeats every failed test as an error; that one is explained.
        Assert.Equal(Verdict.SameFailure, Judge(evidence with { Files = [evidence.Files[0] with { Errors = [$"{TargetTest} [FAIL]"] }] }).Verdict);
    }

    [Fact]
    public void Detail_is_one_short_line()
    {
        TrialResult build = Judge(Evidence(1) with { Diagnostic = "A.cs(1,1): error CS1002: ; expected" });
        TrialResult failure = Judge(Evidence(1, Report(TestOutcome.Failed, new string('x', 500) + "\nsecond line")));

        Assert.Equal("A.cs(1,1): error CS1002: ; expected", build.Detail);
        Assert.Equal(200, failure.Detail!.Length);
    }

    private static TrialResult Judge(TrialEvidence evidence) => TrialJudge.Judge(Target, evidence);

    private static void AssertUnresolved(UnresolvedReason reason, TrialEvidence evidence)
    {
        TrialResult result = Judge(evidence);
        Assert.Equal((Verdict.Unresolved, reason), (result.Verdict, result.Reason));
        Assert.NotNull(result.Detail);
    }
}
