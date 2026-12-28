namespace Cutline.Core.Domain;

public enum Verdict
{
    /// <summary>The target test ran and passed.</summary>
    Pass,

    /// <summary>The target test failed exactly as the exercise says.</summary>
    SameFailure,

    /// <summary>Anything else. Never evidence for or against an edit.</summary>
    Unresolved,
}

public enum UnresolvedReason
{
    /// <summary>The command failed before any test result was written: restore or build.</summary>
    BuildError,

    /// <summary>The trial was stopped at its time limit.</summary>
    Timeout,

    /// <summary>The target test was not reported, or was skipped.</summary>
    MissingTest,

    /// <summary>The target test failed in another way, or in a way that cannot be compared.</summary>
    DifferentFailure,

    /// <summary>The test platform had a problem that no failed test explains.</summary>
    RunnerError,

    /// <summary>Results contradict each other or the exit status.</summary>
    ConflictingResults,
}

/// <summary>What one trial left behind.</summary>
/// <param name="ExitStatus">Exit status of the test command; null when it was stopped at the time limit.</param>
/// <param name="Files">Every result file it wrote.</param>
/// <param name="Duration">Time for the whole trial, copy included.</param>
/// <param name="Diagnostic">First error the command printed. For the reader only; it decides nothing.</param>
public sealed record TrialEvidence(int? ExitStatus, IReadOnlyList<ResultFile> Files, TimeSpan Duration, string? Diagnostic);

/// <param name="Verdict">What the evidence supports.</param>
/// <param name="Reason">Why it is unresolved, or null.</param>
/// <param name="Detail">One line for the reader, or null.</param>
/// <param name="OtherFailures">Failed tests besides the target.</param>
public sealed record TrialResult(Verdict Verdict, UnresolvedReason? Reason = null, string? Detail = null, int OtherFailures = 0);

/// <summary>Turns the evidence of one trial into a verdict about the target test. See ADR-0001.</summary>
public static class TrialJudge
{
    private const int LongestDetail = 200;

    public static TrialResult Judge(TargetFailure target, TrialEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(evidence);

        ReportedTest[] tests = [.. evidence.Files.SelectMany(file => file.Tests)];
        ReportedTest[] reports = [.. tests.Where(test => test.Name == target.Test)];
        int otherFailures = tests.Count(test => test.Outcome == TestOutcome.Failed && test.Name != target.Test);
        bool anyFailure = tests.Any(test => test.Outcome == TestOutcome.Failed);

        TrialResult Unresolved(UnresolvedReason reason, string? detail) =>
            new(Verdict.Unresolved, reason, FirstLine(detail), otherFailures);

        if (evidence.ExitStatus is not { } exitStatus)
        {
            return Unresolved(UnresolvedReason.Timeout, "stopped at the time limit");
        }

        if (evidence.Files.Count == 0)
        {
            return exitStatus == 0
                ? Unresolved(UnresolvedReason.MissingTest, "the command succeeded without any test result")
                : Unresolved(UnresolvedReason.BuildError, evidence.Diagnostic ?? $"exit status {exitStatus} without any test result");
        }

        if (evidence.Files.Select(file => file.Problem).FirstOrDefault(problem => problem is not null) is { } unreadable)
        {
            return Unresolved(UnresolvedReason.RunnerError, unreadable);
        }

        if (evidence.Files.SelectMany(file => file.UnexplainedErrors).FirstOrDefault() is { } error)
        {
            return Unresolved(UnresolvedReason.RunnerError, error);
        }

        if (reports.Length != 1)
        {
            return reports.Length == 0
                ? Unresolved(UnresolvedReason.MissingTest, "the target test was not reported")
                : Unresolved(UnresolvedReason.ConflictingResults, $"the target test was reported {reports.Length} times");
        }

        if (exitStatus == 0 && anyFailure)
        {
            return Unresolved(UnresolvedReason.ConflictingResults, "exit status 0 in spite of a failed test");
        }

        switch (reports[0].Outcome)
        {
            case TestOutcome.Passed when exitStatus != 0 && !anyFailure:
                return Unresolved(UnresolvedReason.RunnerError, $"exit status {exitStatus} without a failed test");
            case TestOutcome.Passed:
                return new TrialResult(Verdict.Pass, OtherFailures: otherFailures);
            case TestOutcome.Failed:
                AssertionSignature? observed = AssertionSignature.Parse(reports[0].FailureMessage);
                return observed == target.Signature
                    ? new TrialResult(Verdict.SameFailure, OtherFailures: otherFailures)
                    : Unresolved(UnresolvedReason.DifferentFailure, observed?.ToString() ?? $"unrecognized: {reports[0].FailureMessage}");
            default:
                return Unresolved(UnresolvedReason.MissingTest, "the target test did not run");
        }
    }

    private static string? FirstLine(string? text)
    {
        string? line = text?.ReplaceLineEndings("\n").Trim().Split('\n')[0].TrimEnd();
        return line?.Length > LongestDetail ? line[..LongestDetail] : line;
    }
}
