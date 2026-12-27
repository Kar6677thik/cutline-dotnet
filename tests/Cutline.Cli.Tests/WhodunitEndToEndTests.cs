using System.Text.Json;
using Cutline.Tests.Shared;

namespace Cutline.Cli.Tests;

/// <summary>Runs the built executable on small real exercises. The complete bundled one is a recorded experiment.</summary>
public sealed class WhodunitEndToEndTests : IDisposable
{
    private readonly CheckoutExercise _checkout = new();

    public void Dispose() => _checkout.Dispose();

    [Fact]
    public async Task Unrelated_failure_is_not_blamed_and_the_original_stays_untouched()
    {
        // "noise" breaks another test in every combination it is part of. Exit status alone would name it.
        _checkout.Redefine(
            CheckoutExercise.Group("noise", CheckoutExercise.Calculator, "Subtotal - Discount + Shipping + Tax", "Subtotal - Discount + Shipping + Tax + 1.00m"),
            CheckoutExercise.Culprit());
        IReadOnlyList<string> before = _checkout.Repository.Fingerprint();

        ProcessResult result = await CutlineProcess.RunAsync("whodunit", "--fixture", _checkout.Root, "--guess", "noise", "--json");

        Assert.True(result.ExitCode == 0, result.Error + result.Output);
        Assert.Equal(before, _checkout.Repository.Fingerprint());
        using var document = JsonDocument.Parse(result.Output);
        JsonElement report = document.RootElement;
        Assert.Equal("global-minimum", report.GetProperty("conclusion").GetString());
        JsonElement answer = Assert.Single(report.GetProperty("minimalSets").EnumerateArray());
        Assert.Equal(["culprit"], answer.GetProperty("groups").EnumerateArray().Select(id => id.GetString()));
        Assert.False(report.GetProperty("guess").GetProperty("correct").GetBoolean());
        Assert.True(report.GetProperty("originalUnchanged").GetBoolean());

        JsonElement noise = report.GetProperty("trials").EnumerateArray()
            .Single(trial => trial.GetProperty("groups").EnumerateArray().Select(id => id.GetString()).SequenceEqual(["noise"]));
        Assert.Equal(("pass", 1), (noise.GetProperty("verdict").GetString(), noise.GetProperty("otherFailures").GetInt32()));
        Assert.Equal(report.GetProperty("trials").GetArrayLength(), result.Error.Split('\n').Count(line => line.StartsWith("trial ", StringComparison.Ordinal)));
        Assert.DoesNotContain(Path.GetTempPath(), result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejected_exercises_run_nothing()
    {
        ProcessResult guess = await CutlineProcess.RunAsync("whodunit", "--fixture", _checkout.Root, "--guess", "nobody");
        _checkout.Repository.Append(CheckoutExercise.Rates, "// changed\n");
        ProcessResult changed = await CutlineProcess.RunAsync("whodunit", "--fixture", _checkout.Root);

        Assert.All([guess, changed], result => Assert.Equal((2, string.Empty), (result.ExitCode, result.Output)));
        Assert.Contains("Unknown edit group 'nobody'", guess.Error, StringComparison.Ordinal);
        Assert.Contains("does not match the hash", changed.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("trial ", guess.Error + changed.Error, StringComparison.Ordinal);
    }
}
