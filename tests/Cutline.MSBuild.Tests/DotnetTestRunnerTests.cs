using Cutline.Core.Application;
using Cutline.Core.Domain;
using Cutline.Tests.Shared;

namespace Cutline.MSBuild.Tests;

public sealed class DotnetTestRunnerTests : IDisposable
{
    private readonly FixtureRepository _repository = new();
    private readonly DirectoryInfo _results = Directory.CreateTempSubdirectory("cutline-results-");

    public void Dispose()
    {
        _repository.Dispose();
        _results.Delete(recursive: true);
    }

    [Fact]
    public async Task Real_run_yields_one_identified_and_timed_file_per_project()
    {
        var output = new List<string>();
        var runner = new DotnetTestRunner(line =>
        {
            lock (output)
            {
                output.Add(line);
            }
        });

        RunEvidence evidence = await runner.RunAsync(Request(["-m:2"]), _results.FullName, TestContext.Current.CancellationToken);

        Assert.True(evidence.ExitStatus == 0, string.Join('\n', output));
        Assert.Equal(["dotnet", "test", "Storefront.slnx", "-m:2", "--logger", "trx", "--results-directory", _results.FullName], evidence.Command);
        Assert.Equal(3, evidence.Files.Count);
        Assert.Equal(3, evidence.Files.Select(file => file.RunId).OfType<Guid>().Distinct().Count());
        Assert.Equal(
            ["tests/Api.Tests/bin/", "tests/Catalog.Tests/bin/", "tests/Identity.Tests/bin/"],
            evidence.Files.Select(file => file.Tests[0].Assembly![..(file.Tests[0].Assembly!.IndexOf("/bin/", StringComparison.Ordinal) + 5)])
                .Order(StringComparer.Ordinal));
        Assert.All(evidence.Files, file => Assert.True(evidence.Window.Contains(file.Interval!, TimeSpan.FromSeconds(1))));
        Assert.All(evidence.Files.SelectMany(file => file.Tests), test => Assert.Equal((TestOutcome.Passed, true), (test.Outcome, test.Interval is not null)));
        Assert.NotEmpty(output);
    }

    [Fact]
    public async Task Cancellation_stops_the_command()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        // The first line arrives before the build starts, so there is still work to interrupt.
        var runner = new DotnetTestRunner(_ => cancellation.Cancel());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => runner.RunAsync(Request([]), _results.FullName, cancellation.Token));

        Assert.Empty(_results.EnumerateFiles("*.trx"));
    }

    [Fact]
    public async Task Time_limit_is_an_environment_failure()
    {
        var runner = new DotnetTestRunner(_ => { });

        var exception = await Assert.ThrowsAsync<EnvironmentFailureException>(() => runner.RunAsync(
            Request([]) with { Timeout = TimeSpan.FromMilliseconds(1) }, _results.FullName, TestContext.Current.CancellationToken));

        Assert.Contains("did not finish", exception.Message, StringComparison.Ordinal);
    }

    private RunRequest Request(string[] arguments) => new(_repository.Solution, _repository.Root, arguments, TimeSpan.FromMinutes(5));
}
