using Cutline.Core.Domain;

namespace Cutline.MSBuild.Tests;

public sealed class TrxReaderTests : IDisposable
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "cutline-trx-target");
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("cutline-trx-");

    public void Dispose() => _directory.Delete(recursive: true);

    [Fact]
    public void Reads_identity_times_outcomes_and_errors()
    {
        ResultFile file = Read($"""
            <?xml version="1.0" encoding="utf-8"?>
            <TestRun id="2aa7c16a-0af8-4922-8d76-2e38603ab05f" xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Times start="2026-12-26T13:44:47.7438534+00:00" finish="2026-12-26T14:44:50.9006999+01:00" />
              <Results>
                <UnitTestResult testId="t1" testName="A.One" duration="00:00:00.0010000" startTime="2026-12-26T13:44:50.7606999+00:00" endTime="2026-12-26T13:44:50.8006999+00:00" outcome="Failed" />
                <UnitTestResult testId="t2" testName="A.Two(x: &quot;1&quot;)" outcome="NotExecuted" />
                <UnitTestResult testId="t3" testName="A.Three" outcome="Passed" />
                <UnitTestResult testId="t4" testName="A.Four" outcome="Inconclusive" />
              </Results>
              <TestDefinitions>
                <UnitTest id="t1"><TestMethod codeBase="{Path.Combine(Root, "tests", "A", "bin", "A.dll")}" /></UnitTest>
              </TestDefinitions>
              <ResultSummary outcome="Failed"><RunInfos>
                <RunInfo outcome="Error"><Text>A.One [FAIL]</Text></RunInfo>
                <RunInfo outcome="Warning"><Text>nothing serious</Text></RunInfo>
              </RunInfos></ResultSummary>
            </TestRun>
            """);

        Assert.Null(file.Problem);
        Assert.Equal(Guid.Parse("2aa7c16a-0af8-4922-8d76-2e38603ab05f"), file.RunId);
        Assert.Equal(TimeSpan.FromTicks(31_568_465), file.Interval!.Length);
        Assert.Equal(
            [("t1", TestOutcome.Failed), ("t2", TestOutcome.Skipped), ("t3", TestOutcome.Passed), ("t4", TestOutcome.Unknown)],
            file.Tests.Select(test => (test.Id, test.Outcome)));
        Assert.Equal("tests/A/bin/A.dll", file.Tests[0].Assembly);
        Assert.Equal(TimeSpan.FromMilliseconds(1), file.Tests[0].Duration);
        Assert.Equal(TimeSpan.FromMilliseconds(40), file.Tests[0].Interval!.Length);
        Assert.Equal("A.Two(x: \"1\")", file.Tests[1].Name);
        Assert.Equal((null, null, null), (file.Tests[1].Assembly, file.Tests[1].Duration, file.Tests[1].Interval));
        Assert.Equal(["A.One [FAIL]"], file.Errors);
        Assert.Equal((null, null), (file.Tests[0].FailureMessage, file.Tests[1].FailureMessage));
    }

    [Fact]
    public void Failure_message_keeps_its_lines_and_loses_the_target_path()
    {
        string path = Path.Combine(Root, "a.txt");
        ResultFile file = Read($"""
            <TestRun><Results><UnitTestResult testId="t1" testName="A.One" outcome="Failed"><Output><ErrorInfo>
            <Message>first
            {path}</Message>
            </ErrorInfo></Output></UnitTestResult></Results></TestRun>
            """);

        Assert.Equal("first\na.txt", file.Tests[0].FailureMessage);
    }

    [Theory]
    [InlineData("id=\"\"", "start=\"2026-12-26T13:44:47\" finish=\"2026-12-26T13:44:48\"")] // No offset.
    [InlineData("id=\"nonsense\"", "start=\"yesterday\"")]
    [InlineData("id=\"00000000-0000-0000-0000-000000000000\"", "start=\"2026-12-26T13:44:48+00:00\" finish=\"2026-12-26T13:44:47+00:00\"")]
    [InlineData("", "")]
    public void Missing_or_malformed_identity_and_times_are_null(string identity, string times)
    {
        ResultFile file = Read($"<TestRun {identity}><Times {times} /></TestRun>");

        Assert.Equal((null, null, null), (file.Problem, file.RunId, file.Interval));
    }

    [Theory]
    [InlineData("<TestRun><Results>")]
    [InlineData("")]
    [InlineData("<html />")]
    [InlineData("<!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/hostname\">]><TestRun>&e;</TestRun>")]
    public void Unreadable_file_is_a_stated_problem(string content) => Assert.NotNull(Read(content).Problem);

    [Fact]
    public void Empty_folder_has_no_files() => Assert.Empty(new TrxReader(Root).ReadAll(_directory.FullName));

    private ResultFile Read(string content)
    {
        File.WriteAllText(Path.Combine(_directory.FullName, "result.trx"), content);
        return Assert.Single(new TrxReader(Root).ReadAll(_directory.FullName));
    }
}
