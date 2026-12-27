using Cutline.Core.Application;
using Cutline.Core.Domain;

namespace Cutline.Cli.Tests;

/// <summary>Fixed evidence in, golden text out. Real runs have times and identities that differ every time.</summary>
public sealed class RunFormatterTests
{
    private const string Api = "tests/Api.Tests/Api.Tests.csproj";
    private const string Catalog = "tests/Catalog.Tests/Catalog.Tests.csproj";
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly RecordedRun Passed = new(
        "20260101T120000000Z-abcdef",
        "/cache/results",
        new RunReport(
            ["dotnet", "test", "Storefront.slnx", "--logger", "trx", "--results-directory", "/cache/results"],
            0,
            RunOutcome.Passed,
            Span(0, 9.5),
            Completeness.Complete,
            1,
            1,
            [new SuiteRun(Api, new Guid("11111111-1111-1111-1111-111111111111"), Span(1, 4.25), [Test("1", "ApiTests.One", TestOutcome.Passed, Span(3, 3.5))])],
            []),
        new RunHistory([], 0),
        TimeSpan.FromSeconds(1.25));

    private static readonly RecordedRun Mixed = Passed with
    {
        Report = Passed.Report with
        {
            Command = ["dotnet", "test", "My App.slnx"],
            ExitStatus = 1,
            Outcome = RunOutcome.TestFailureAndRunnerError,
            Completeness = Completeness.Incomplete,
            DeclaredProjects = 3,
            ReportedProjects = 2,
            Suites =
            [
                .. Passed.Report.Suites,
                new SuiteRun(
                    Catalog,
                    null,
                    null,
                    [
                        Test("2", "CatalogTests.One(name: \"Zoë\")", TestOutcome.Failed, null),
                        Test("3", "CatalogTests.Three", TestOutcome.Unknown, null),
                        Test("4", "CatalogTests.Two", TestOutcome.Skipped, null),
                    ]),
            ],
            Issues =
            [
                new RunIssue(RunIssueCode.MissingResults, "tests/Identity.Tests/Identity.Tests.csproj", "no test result"),
                new RunIssue(RunIssueCode.TimingUnavailable, Catalog, "the result file has no usable run identity"),
            ],
        },
        History = new RunHistory([new PastRun("a", RunOutcome.Passed), new PastRun("b", RunOutcome.TestFailure)], 1),
    };

    [Fact]
    public void Passed_run_matches_its_golden_files() => AssertGoldens("run-passed", Passed);

    [Fact]
    public void Mixed_run_matches_its_golden_files() => AssertGoldens("run-mixed", Mixed);

    private static void AssertGoldens(string name, RecordedRun run)
    {
        Assert.Equal(Golden(name + ".txt"), new TextFormatter(useColor: false).FormatRun(run));
        Assert.Equal(Golden(name + ".json"), JsonRunFormatter.Format(run));
    }

    private static string Golden(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Goldens", name));

    private static TimeInterval Span(double start, double finish) =>
        TimeInterval.Create(Start.AddSeconds(start), Start.AddSeconds(finish))!;

    private static ReportedTest Test(string id, string name, TestOutcome outcome, TimeInterval? interval) =>
        new(id, name, outcome, null, interval is null ? null : TimeSpan.FromMilliseconds(12), interval);
}
