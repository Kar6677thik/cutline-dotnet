using Cutline.Cli;
using Cutline.Core.Domain;

namespace Cutline.Cli.Tests;

public sealed class CommandLineTests : IDisposable
{
    private readonly string _solution = Path.Combine(Path.GetTempPath(), $"cutline-{Guid.NewGuid():N}.sln");

    public CommandLineTests() => File.WriteAllText(_solution, string.Empty);

    public void Dispose() => File.Delete(_solution);

    [Fact]
    public void Plan_accepts_options_in_any_order()
    {
        var plan = Assert.IsType<PlanCommand>(CommandLine.Parse(["plan", "--json", "--base", "main~1", "--solution", _solution]));

        Assert.Equal(OutputFormat.Json, plan.Format);
        Assert.Equal((_solution, "main~1"), (plan.Request.SolutionPath, plan.Request.BaseRevision));
    }

    [Theory]
    [InlineData("frobnicate")]
    [InlineData("plan --base HEAD")]
    [InlineData("plan --solution {solution}")]
    [InlineData("plan --solution missing.sln --base HEAD")]
    [InlineData("plan --solution project.csproj --base HEAD")]
    [InlineData("plan --solution {solution} --base HEAD --base HEAD")]
    [InlineData("plan --solution {solution} --base HEAD --plain --json")]
    [InlineData("plan --solution {solution} --base HEAD --skip-unaffected")]
    [InlineData("plan --solution {solution} --base HEAD extra")]
    [InlineData("plan --solution {solution} --base")]
    [InlineData("why --solution {solution} --base HEAD")]
    [InlineData("why A B --solution {solution} --base HEAD")]
    [InlineData("why A --solution {solution} --base HEAD --json")]
    [InlineData("why A --solution {solution} --base HEAD -- --no-build")]
    [InlineData("plan --solution {solution} --base HEAD --timeout-minutes 5")]
    [InlineData("run")]
    [InlineData("run extra --solution {solution}")]
    [InlineData("run --solution {solution} --base HEAD")]
    [InlineData("run --solution {solution} --timeout-minutes 0")]
    [InlineData("run --solution {solution} --timeout-minutes 1441")]
    [InlineData("run --solution {solution} --timeout-minutes soon")]
    [InlineData("run --solution {solution} --no-build")]
    [InlineData("run --solution {solution} -- --filter Name~A")]
    [InlineData("run --solution {solution} -- -p:VSTestTestCaseFilter=A")]
    [InlineData("run --solution {solution} -- --logger trx")]
    [InlineData("run --solution {solution} -- --results-directory out")]
    [InlineData("run --solution {solution} -- --configuration")]
    [InlineData("run --solution {solution} -- --configuration Debug;VSTestTestCaseFilter=A")]
    [InlineData("run --solution {solution} -- -m:0")]
    [InlineData("run --solution {solution} -- Other.slnx")]
    [InlineData("run --solution {solution} --fixture .")]
    [InlineData("plan --solution {solution} --base HEAD --guess a")]
    [InlineData("whodunit")]
    [InlineData("whodunit extra --fixture .")]
    [InlineData("whodunit --fixture . --solution {solution}")]
    [InlineData("whodunit --fixture . --base HEAD")]
    [InlineData("whodunit --fixture . --timeout-minutes 61")]
    [InlineData("whodunit --fixture . -- --no-build")]
    public void Malformed_requests_are_rejected(string line)
    {
        string[] arguments = [.. line.Split(' ').Select(argument => argument == "{solution}" ? _solution : argument)];

        Assert.Throws<InvalidRequestException>(() => CommandLine.Parse(arguments));
    }

    [Fact]
    public void Run_defaults_to_the_plain_solution_command()
    {
        var run = Assert.IsType<RunCommand>(CommandLine.Parse(["run", "--solution", _solution]));

        Assert.Equal((_solution, TimeSpan.FromHours(1), OutputFormat.Default), (run.SolutionPath, run.Timeout, run.Format));
        Assert.Empty(run.Arguments);
    }

    [Fact]
    public void Run_passes_harmless_arguments_on_unchanged()
    {
        string[] forwarded = ["--no-build", "-c", "Release", "-m:2", "--nologo", "--no-restore"];

        var run = Assert.IsType<RunCommand>(CommandLine.Parse(
            ["run", "--timeout-minutes", "5", "--solution", _solution, "--json", "--", .. forwarded]));

        Assert.Equal(forwarded, run.Arguments);
        Assert.Equal((TimeSpan.FromMinutes(5), OutputFormat.Json), (run.Timeout, run.Format));
    }

    [Fact]
    public void Whodunit_takes_a_fixture_a_guess_and_a_trial_limit()
    {
        var full = Assert.IsType<WhodunitCommand>(CommandLine.Parse(["whodunit", "--guess", "a, b", "--fixture", "x", "--timeout-minutes", "9", "--json"]));
        var bare = Assert.IsType<WhodunitCommand>(CommandLine.Parse(["whodunit", "--fixture", "x"]));

        Assert.Equal(["a", "b"], full.Guess!);
        Assert.Equal((Path.GetFullPath("x"), TimeSpan.FromMinutes(9), OutputFormat.Json), (full.Request.FixtureDirectory, full.Request.TrialLimit, full.Format));
        Assert.Equal((null, TimeSpan.FromMinutes(5), OutputFormat.Default), (bare.Guess, bare.Request.TrialLimit, bare.Format));
    }

    [Theory]
    [InlineData]
    [InlineData("--help")]
    [InlineData("plan", "-h")]
    public void Help_is_offered(params string[] arguments) => Assert.IsType<HelpCommand>(CommandLine.Parse(arguments));

    [Fact]
    public void Color_only_adds_escapes_to_headings()
    {
        var plan = new TestPlan("A.slnx", "abc", PlanMode.Evidence, [], [], [], [], []);

        string plain = new TextFormatter(useColor: false).FormatPlan(plan);
        string colored = new TextFormatter(useColor: true).FormatPlan(plan);

        Assert.DoesNotContain('\u001b', plain);
        Assert.Contains('\u001b', colored);
        Assert.Equal(plain, colored.Replace("\u001b[1m", string.Empty, StringComparison.Ordinal).Replace("\u001b[0m", string.Empty, StringComparison.Ordinal));
    }
}
