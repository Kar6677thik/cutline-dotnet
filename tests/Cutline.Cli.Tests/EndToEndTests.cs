using Cutline.Tests.Shared;

namespace Cutline.Cli.Tests;

public sealed class EndToEndTests : IDisposable
{
    private readonly FixtureRepository _repository = new();

    public void Dispose() => _repository.Dispose();

    [Theory]
    [InlineData("--plain", "plan-catalog.txt")]
    [InlineData("--json", "plan-catalog.json")]
    public async Task Catalog_change_matches_the_golden_plan_and_leaves_the_target_untouched(string format, string golden)
    {
        _repository.Append("src/Catalog/PriceList.cs", "// changed\n");
        IReadOnlyList<string> before = _repository.Fingerprint();

        ProcessResult result = await PlanAsync(format);

        AssertGolden(golden, result);
        Assert.Equal(before, _repository.Fingerprint());
    }

    [Fact]
    public async Task Redirected_output_is_plain_without_the_flag()
    {
        _repository.Append("src/Catalog/PriceList.cs", "// changed\n");

        AssertGolden("plan-catalog.txt", await PlanAsync());
    }

    [Fact]
    public async Task Redirected_output_is_utf8_on_every_platform()
    {
        _repository.Write("notes/überblick.md", "notes\n");

        ProcessResult result = await PlanAsync("--json");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("\"path\": \"notes/überblick.md\"", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Shared_setting_and_lockfile_changes_match_the_golden_fallback()
    {
        _repository.Append("Directory.Build.props", "<!-- changed -->\n");
        _repository.Write("src/Api/packages.lock.json", "{}\n");
        _repository.Write("docs/notes.md", "notes\n");
        _repository.Delete("src/Catalog/PriceList.cs");

        AssertGolden("plan-fallback.txt", await PlanAsync("--plain"));
    }

    [Fact]
    public async Task Why_matches_the_golden_explanation_of_a_tie()
    {
        _repository.Append("src/Catalog/PriceList.cs", "// changed\n");
        _repository.Append("src/Identity/AccessPolicy.cs", "// changed\n");

        AssertGolden("why-api-tie.txt", await CutlineProcess.RunAsync(
            "why", "Api.Tests", "--solution", _repository.Solution, "--base", _repository.BaseCommit));
    }

    [Fact]
    public async Task Failed_evaluation_still_produces_a_full_plan()
    {
        _repository.Write("src/Identity/Identity.csproj", "<Project");
        IReadOnlyList<string> before = _repository.Fingerprint();

        ProcessResult result = await PlanAsync("--plain");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("mode: full-fallback", result.Output, StringComparison.Ordinal);
        Assert.Contains("3 declared test project(s), none skipped", result.Output, StringComparison.Ordinal);
        Assert.Contains("- src/Identity/Identity.csproj: evaluation failed", result.Output, StringComparison.Ordinal);
        Assert.Equal(before, _repository.Fingerprint());
    }

    [Fact]
    public async Task Errors_use_stderr_and_distinct_exit_codes()
    {
        ProcessResult usage = await CutlineProcess.RunAsync("plan", "--solution", _repository.Solution);
        ProcessResult revision = await CutlineProcess.RunAsync("plan", "--solution", _repository.Solution, "--base", "nope");
        _repository.Write("Storefront.slnx", "<Solution><Project");
        ProcessResult solution = await PlanAsync();

        Assert.Equal((2, 2, 3), (usage.ExitCode, revision.ExitCode, solution.ExitCode));
        Assert.All([usage, revision, solution], result =>
        {
            Assert.Empty(result.Output);
            Assert.StartsWith("cutline: ", result.Error, StringComparison.Ordinal);
        });
    }

    private Task<ProcessResult> PlanAsync(params string[] options) => CutlineProcess.RunAsync(
        ["plan", "--solution", _repository.Solution, "--base", _repository.BaseCommit, .. options]);

    private void AssertGolden(string name, ProcessResult result)
    {
        Assert.Equal(string.Empty, result.Error);
        Assert.Equal(0, result.ExitCode);
        string expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Goldens", name));
        Assert.Equal(expected, result.Output.Replace(_repository.BaseCommit, "<base>", StringComparison.Ordinal));
    }
}
