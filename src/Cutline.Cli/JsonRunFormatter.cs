using Cutline.Core.Application;
using Cutline.Core.Domain;

namespace Cutline.Cli;

/// <summary>
/// The machine-readable contract of <c>run</c>, versioned separately from the plan. It is written field by field so
/// that renaming a domain type cannot change it.
/// </summary>
internal static class JsonRunFormatter
{
    private const int SchemaVersion = 1;

    public static string Format(RecordedRun run)
    {
        RunReport report = run.Report;
        return JsonOutput.Serialize(new
        {
            SchemaVersion,
            run.RunId,
            report.Command,
            report.ExitStatus,
            Outcome = Labels.Of(report.Outcome),
            StartedAt = report.Window.Start,
            FinishedAt = report.Window.Finish,
            Completeness = Labels.Of(report.Completeness),
            report.DeclaredProjects,
            report.ReportedProjects,
            Tests = new
            {
                Passed = report.Count(TestOutcome.Passed),
                Failed = report.Count(TestOutcome.Failed),
                Skipped = report.Count(TestOutcome.Skipped),
                Unknown = report.Count(TestOutcome.Unknown),
            },
            Suites = report.Suites.Select(suite => new
            {
                suite.Project,
                suite.RunId,
                Timing = Interval(suite.Timing),
                Tests = suite.Tests.Select(test => new
                {
                    test.Id,
                    test.Name,
                    Outcome = Labels.Of(test.Outcome),
                    DurationMs = test.Duration?.TotalMilliseconds,
                    Timing = Interval(test.Interval),
                }),
            }),
            Issues = report.Issues.Select(issue => new
            {
                Code = Labels.Of(issue.Code),
                issue.Subject,
                issue.Detail,
            }),
            History = new
            {
                EarlierRuns = run.History.Runs.Count,
                LastOutcome = run.History.Runs is [.., PastRun last] ? Labels.Of(last.Outcome) : null,
                run.History.IgnoredRecords,
            },
            DiagnosticMs = run.DiagnosticTime.TotalMilliseconds,
            run.ResultsDirectory,
        });
    }

    private static object? Interval(TimeInterval? interval) => interval is null
        ? null
        : new { StartedAt = interval.Start, FinishedAt = interval.Finish };
}
