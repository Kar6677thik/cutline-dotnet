using System.Globalization;
using System.Text;
using Cutline.Core.Application;
using Cutline.Core.Domain;

namespace Cutline.Cli;

internal sealed partial class TextFormatter
{
    public string FormatRun(RecordedRun run)
    {
        RunReport report = run.Report;
        var text = new StringBuilder();
        AppendLine(text, 0, $"run: {run.RunId}");
        AppendLine(text, 0, $"command: {StandaloneCommand.Text(report.Command)}");
        AppendLine(text, 0, $"exit status: {report.ExitStatus.ToString(CultureInfo.InvariantCulture)}, forwarded unchanged");
        AppendLine(text, 0, $"outcome: {Labels.Of(report.Outcome)}");
        AppendLine(text, 0, $"tests: {Counts(report.Count)}");
        AppendLine(text, 0, $"declared test projects: {report.ReportedProjects} of {report.DeclaredProjects} reported, "
            + $"completeness {Labels.Of(report.Completeness)}");
        AppendLine(text, 0, $"wall time: {Seconds(report.Window.Length)}, plus {Seconds(run.DiagnosticTime)} for diagnostics");
        AppendLine(text, 0, $"history: {Describe(run.History)}");

        if (report.Count(TestOutcome.Failed) > 0)
        {
            AppendHeading(text, "Failed tests");
            foreach (SuiteRun suite in report.Suites)
            {
                foreach (ReportedTest test in suite.Tests.Where(test => test.Outcome == TestOutcome.Failed))
                {
                    AppendLine(text, 1, $"- {suite.Project}: {test.Name.ReplaceLineEndings(" ")}");
                }
            }
        }

        if (report.Issues.Count > 0)
        {
            AppendHeading(text, "Issues: what weakens this evidence");
            foreach (RunIssue issue in report.Issues)
            {
                AppendLine(text, 1, $"- {Labels.Of(issue.Code)}: {issue.Subject}: {issue.Detail.ReplaceLineEndings(" ")}");
            }
        }

        if (report.Suites.Count > 0)
        {
            AppendHeading(text, "Test projects by path; this is not the order they ran in");
            foreach (SuiteRun suite in report.Suites)
            {
                string timing = suite.Timing is { } interval ? Seconds(interval.Length) : "unknown time";
                AppendLine(text, 1, $"- {suite.Project}: {Counts(suite.Count)}, {timing}");
            }
        }

        return text.ToString();
    }

    private static string Counts(Func<TestOutcome, int> count)
    {
        string counts = $"{count(TestOutcome.Passed)} passed, {count(TestOutcome.Failed)} failed, {count(TestOutcome.Skipped)} skipped";
        int unknown = count(TestOutcome.Unknown);
        return unknown == 0 ? counts : $"{counts}, {unknown} unknown";
    }

    private static string Describe(RunHistory history)
    {
        string runs = history.Runs is [.., PastRun last]
            ? $"{history.Runs.Count} earlier run(s), last outcome {Labels.Of(last.Outcome)}"
            : "none yet, so earlier outcomes and durations are unknown";
        return history.IgnoredRecords == 0
            ? runs
            : $"{runs}; {history.IgnoredRecords} interrupted or unreadable record(s) ignored";
    }

    private static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture) + " s";
}
