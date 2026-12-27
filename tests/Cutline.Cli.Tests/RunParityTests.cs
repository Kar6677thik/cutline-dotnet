using System.Text.Json;
using System.Xml.Linq;
using Cutline.Tests.Shared;

namespace Cutline.Cli.Tests;

/// <summary>
/// Compares <c>cutline run</c> with <c>dotnet test</c> on the real fixture. The expected side is read from TRX by a
/// separate, minimal reader, so a mistake in Cutline's own reader cannot hide itself.
/// </summary>
public sealed class RunParityTests : IDisposable
{
    private readonly FixtureRepository _repository = new();
    private readonly DirectoryInfo _outside = Directory.CreateTempSubdirectory("cutline-parity-");

    private string Cache => Path.Combine(_outside.FullName, "cache");

    public void Dispose()
    {
        _repository.Dispose();
        _outside.Delete(recursive: true);
    }

    [Fact]
    public async Task Passing_solution_matches_and_becomes_history()
    {
        using JsonDocument run = await AssertParityAsync(expectedExitStatus: 0, "passed", "complete");
        Assert.Equal(0, run.RootElement.GetProperty("history").GetProperty("earlierRuns").GetInt32());
        Assert.All(run.RootElement.GetProperty("suites").EnumerateArray(), suite =>
            Assert.Equal(JsonValueKind.Object, suite.GetProperty("timing").ValueKind));

        ProcessResult second = await CutlineProcess.RunWithCacheAsync(
            Cache, "run", "--solution", _repository.Solution, "--", "--no-build", "-m:2");

        Assert.Equal(0, second.ExitCode);
        Assert.Contains("\nhistory: 1 earlier run(s), last outcome passed\n", second.Output, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001b', second.Output);
        Assert.Contains("Api.Tests.dll", second.Error, StringComparison.Ordinal);

        // Build output is ignored by the fixture; anything else in the target would show up here.
        Assert.Empty(_repository.Git("status", "--porcelain"));
        Assert.Empty(Directory.EnumerateFiles(_repository.Root, "*.trx", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Failing_tests_match()
    {
        _repository.Replace("src/Catalog/PriceList.cs", "12.50m", "12.75m");

        using JsonDocument run = await AssertParityAsync(expectedExitStatus: 1, "test-failure", "complete");

        Assert.Equal(2, run.RootElement.GetProperty("tests").GetProperty("failed").GetInt32());
        Assert.Empty(run.RootElement.GetProperty("issues").EnumerateArray());
    }

    [Fact]
    public async Task Build_error_matches_and_is_a_runner_error()
    {
        _repository.Append("tests/Catalog.Tests/PriceListTests.cs", "not C#\n");

        using JsonDocument run = await AssertParityAsync(expectedExitStatus: 1, "runner-error", "incomplete");

        AssertCatalogIsMissing(run);
    }

    [Fact]
    public async Task Build_error_next_to_a_failing_test_is_both()
    {
        _repository.Append("tests/Catalog.Tests/PriceListTests.cs", "not C#\n");
        _repository.Replace("src/Identity/AccessPolicy.cs", "!string.IsNullOrWhiteSpace(userName)", "userName is not null");

        using JsonDocument run = await AssertParityAsync(expectedExitStatus: 1, "test-failure-and-runner-error", "incomplete");

        AssertCatalogIsMissing(run);
    }

    [Fact]
    public async Task Refused_requests_run_nothing()
    {
        ProcessResult filtered = await CutlineProcess.RunWithCacheAsync(
            Cache, "run", "--solution", _repository.Solution, "--", "--filter", "Name~Mug");
        ProcessResult inside = await CutlineProcess.RunWithCacheAsync(
            Path.Combine(_repository.Root, ".cache"), "run", "--solution", _repository.Solution);

        Assert.All([filtered, inside], result => Assert.Equal((2, string.Empty), (result.ExitCode, result.Output)));
        Assert.False(Directory.Exists(Cache));
        Assert.Empty(_repository.Git("status", "--porcelain", "--ignored"));
    }

    private static void AssertCatalogIsMissing(JsonDocument run)
    {
        JsonElement issue = Assert.Single(run.RootElement.GetProperty("issues").EnumerateArray());
        Assert.Equal("missing-results", issue.GetProperty("code").GetString());
        Assert.Equal("tests/Catalog.Tests/Catalog.Tests.csproj", issue.GetProperty("subject").GetString());
    }

    private async Task<JsonDocument> AssertParityAsync(int expectedExitStatus, string outcome, string completeness)
    {
        string plainResults = Path.Combine(_outside.FullName, "plain");
        ProcessResult plain = await CutlineProcess.DotnetAsync(
            null, "test", _repository.Solution, "-m:2", "--logger", "trx", "--results-directory", plainResults);
        ProcessResult cutline = await CutlineProcess.RunWithCacheAsync(
            Cache, "run", "--solution", _repository.Solution, "--json", "--", "-m:2");

        Assert.Equal(expectedExitStatus, plain.ExitCode);
        Assert.Equal(plain.ExitCode, cutline.ExitCode);
        JsonDocument run = JsonDocument.Parse(cutline.Output);
        Assert.Equal(plain.ExitCode, run.RootElement.GetProperty("exitStatus").GetInt32());
        Assert.Equal(outcome, run.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(completeness, run.RootElement.GetProperty("completeness").GetString());

        string[] expected =
        [
            .. Directory.EnumerateFiles(plainResults, "*.trx")
                .SelectMany(file => XDocument.Load(file).Descendants())
                .Where(element => element.Name.LocalName == "UnitTestResult")
                .Select(test => $"{test.Attribute("testId")!.Value} {test.Attribute("testName")!.Value} {test.Attribute("outcome")!.Value.ToLowerInvariant()}")
                .Order(StringComparer.Ordinal),
        ];
        Assert.NotEmpty(expected);
        Assert.Equal(expected, run.RootElement.GetProperty("suites").EnumerateArray()
            .SelectMany(suite => suite.GetProperty("tests").EnumerateArray())
            .Select(test => $"{test.GetProperty("id").GetString()} {test.GetProperty("name").GetString()} {test.GetProperty("outcome").GetString()}")
            .Order(StringComparer.Ordinal));
        return run;
    }
}
