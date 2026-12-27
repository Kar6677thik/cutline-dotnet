using System.Text.Json.Nodes;
using Cutline.Core.Application;
using Cutline.Core.Domain;
using Cutline.Tests.Shared;

namespace Cutline.Trials.Tests;

/// <summary>Complete searches with real builds. They are small, because each trial builds and tests a solution.</summary>
public sealed class FlakyScenarioTests : ScenarioTests
{
    [Fact]
    public async Task Failure_that_does_not_repeat_is_inconclusive()
    {
        // The edit counts its runs outside the copy: it fails twice, which is enough to start the search, and then passes.
        string counter = Path.Combine(Checkout.Root, "bin", "runs.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(counter)!);
        string path = JsonValue.Create(counter).ToJsonString();
        Checkout.Redefine(CheckoutExercise.Group(
            "flaky",
            CheckoutExercise.Calculator,
            "decimal eligible = subtotal;",
            $"if (subtotal == 100.00m) {{ System.IO.File.AppendAllText({path}, \"x\"); }} "
            + $"decimal eligible = subtotal == 100.00m && new System.IO.FileInfo({path}).Length <= 2 ? 0.00m : subtotal;"));

        // The counter is outside the trial on purpose, so the fixture folder does change here.
        WhodunitReport report = await SolveAsync(expectUnchanged: false);

        Assert.Equal(ConclusionKind.Inconclusive, report.Conclusion.Kind);
        Assert.Empty(report.Conclusion.MinimalSets);
        SubsetVerdict flaky = report.Verdicts.Single(item => item.Edits == EditSet.Full(1));
        Assert.Equal((Verdict.Unresolved, UnresolvedReason.ConflictingResults), (flaky.Verdict, flaky.Reason));
        Assert.Equal([flaky.Edits], report.Conclusion.UnresolvedAlternatives);
    }
}

public sealed class BrokenSubsetScenarioTests : ScenarioTests
{
    [Fact]
    public async Task Edit_that_does_not_compile_alone_leaves_the_pair_undecided()
    {
        // "use" needs the constant that "define" introduces.
        Checkout.Redefine(
            CheckoutExercise.Group("define", CheckoutExercise.Rates, "decimal FreeShippingThreshold = 85.00m;", "decimal FreeShippingThreshold = 85.00m; public const decimal NetThreshold = 105.00m;"),
            CheckoutExercise.Group("use", CheckoutExercise.Calculator, "Rates.FreeShippingThreshold", "Rates.NetThreshold"));

        WhodunitReport report = await SolveAsync(expectUnchanged: true);

        Assert.Equal(ConclusionKind.Inconclusive, report.Conclusion.Kind);
        MinimalSet pair = Assert.Single(report.Conclusion.MinimalSets);
        Assert.Equal((EditSet.Full(2), false), (pair.Edits, pair.Confirmed));
        Assert.Equal([EditSet.Of([1])], pair.UnresolvedNeighbours);
        SubsetVerdict broken = report.Verdicts.Single(item => item.Edits == EditSet.Of([1]));
        Assert.Equal((UnresolvedReason.BuildError, 3), (broken.Reason, broken.Runs));
        Assert.Contains("error CS0117", broken.Detail, StringComparison.Ordinal);
        Assert.StartsWith("src/Checkout/CheckoutCalculator.cs(", broken.Detail!.Replace('\\', '/'), StringComparison.Ordinal);
    }
}

public abstract class ScenarioTests : IDisposable
{
    private readonly List<string> _diagnostics = [];

    internal CheckoutExercise Checkout { get; } = new();

    public void Dispose()
    {
        Checkout.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Solves the exercise and checks the original with a fingerprint that does not come from the product.</summary>
    protected async Task<WhodunitReport> SolveAsync(bool expectUnchanged)
    {
        IReadOnlyList<string> before = Checkout.Repository.Fingerprint();
        WhodunitReport report;
        using (var runner = new DotnetTrialRunner(Checkout.Root, _diagnostics.Add))
        {
            report = await new SolveExercise(new ExerciseReader(), new NoGuess(), runner, (_, _) => { }, TimeProvider.System).ExecuteAsync(
                new WhodunitRequest(Checkout.Root, TimeSpan.FromMinutes(5)), TestContext.Current.CancellationToken);
        }

        Assert.Empty(_diagnostics);
        Assert.Equal(expectUnchanged, report.OriginalUnchanged);
        if (expectUnchanged)
        {
            Assert.Equal(before, Checkout.Repository.Fingerprint());
        }

        return report;
    }

    private sealed class NoGuess : IGuessSource
    {
        public Task<EditSet?> AskAsync(Exercise exercise, CancellationToken cancellationToken) => Task.FromResult<EditSet?>(null);
    }
}
