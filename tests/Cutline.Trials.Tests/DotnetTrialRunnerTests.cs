using System.Diagnostics;
using System.Text.Json.Nodes;
using Cutline.Core.Domain;
using Cutline.Tests.Shared;

namespace Cutline.Trials.Tests;

/// <summary>Single real trials: what the runner hands over, and what it leaves behind.</summary>
public sealed class DotnetTrialRunnerTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);
    private const string SecretName = "CUTLINE_TEST_TOKEN";
    private readonly CheckoutExercise _checkout = new();
    private readonly List<string> _diagnostics = [];

    public void Dispose()
    {
        _checkout.Dispose();
        Assert.Empty(_diagnostics);
    }

    [Fact]
    public async Task Other_failure_of_the_target_is_not_the_target_failure()
    {
        // Both conditions of the regression, but another fee: the same test fails with another amount.
        _checkout.Redefine(
            CheckoutExercise.Culprit(),
            CheckoutExercise.Group("fee", CheckoutExercise.Rates, "StandardShipping = 5.00m", "StandardShipping = 6.00m"));
        Exercise exercise = new ExerciseReader().Read(_checkout.Root);
        using var runner = CreateRunner();

        TrialEvidence evidence = await runner.RunAsync(exercise, EditSet.Full(2), Limit, TestContext.Current.CancellationToken);

        TrialResult result = TrialJudge.Judge(exercise.Target, evidence);
        Assert.Equal((Verdict.Unresolved, UnresolvedReason.DifferentFailure), (result.Verdict, result.Reason));
        Assert.Equal("Assert.Equal, expected 0.00, actual 6.00", result.Detail);
        Assert.Equal(1, result.OtherFailures); // The test of a small cart fails, too.
        Assert.Equal(1, evidence.ExitStatus);
    }

    [Fact]
    public async Task Time_limit_ends_the_trial_and_not_the_search()
    {
        Exercise exercise = HangingExercise(out string marker);
        using var runner = CreateRunner();

        TrialEvidence evidence = await runner.RunAsync(exercise, EditSet.Empty, TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);

        Assert.Null(evidence.ExitStatus);
        Assert.Equal(UnresolvedReason.Timeout, TrialJudge.Judge(exercise.Target, evidence).Reason);
        Assert.False(File.Exists(marker));
    }

    [Fact]
    public async Task Trial_sees_no_foreign_variable_and_cancellation_kills_it_and_removes_the_copy()
    {
        Exercise exercise = HangingExercise(out string marker);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        Environment.SetEnvironmentVariable(SecretName, "secret");
        var runner = CreateRunner();

        Task<TrialEvidence> trial = runner.RunAsync(exercise, EditSet.Full(1), Limit, cancellation.Token);
        await WaitForFileAsync(marker, trial);
        string[] content = await File.ReadAllLinesAsync(marker, TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => trial);
        runner.Dispose();

        (int processId, string baseDirectory) = (int.Parse(content[0], System.Globalization.CultureInfo.InvariantCulture), content[1]);
        Assert.Equal("absent", content[2]);
        Assert.Contains(TrialFolders.Prefix, baseDirectory, StringComparison.Ordinal);
        Assert.False(Directory.Exists(baseDirectory));
        Assert.False(Directory.Exists(SessionOf(baseDirectory)));
        Assert.False(IsRunning(processId), "The test process outlived its trial.");
    }

    [Fact]
    public async Task Missing_sdk_is_an_environment_failure()
    {
        _checkout.Repository.Replace("global.json", "10.0.401", "10.0.999");
        _checkout.ChangeManifest(manifest => manifest["sdk"] = "10.0.999");
        _checkout.Redefine(CheckoutExercise.Culprit());
        using var runner = CreateRunner();

        var exception = await Assert.ThrowsAsync<EnvironmentFailureException>(() => runner.RunAsync(
            new ExerciseReader().Read(_checkout.Root), EditSet.Empty, Limit, TestContext.Current.CancellationToken));

        Assert.Contains("needs .NET SDK 10.0.999", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Folders_of_other_sessions_are_left_alone()
    {
        DirectoryInfo other = Directory.CreateTempSubdirectory(TrialFolders.Prefix);
        try
        {
            using (var folders = new TrialFolders(_diagnostics.Add))
            {
                TrialFolder folder = folders.Create(new Dictionary<string, string> { ["a/b.txt"] = "text" });
                Assert.Equal("text", File.ReadAllText(Path.Combine(folder.Source, "a", "b.txt")));
                folders.Delete(folder);
                Assert.False(Directory.Exists(folder.Root));
            }

            Assert.True(other.Exists);
        }
        finally
        {
            other.Delete();
        }
    }

    [Fact]
    public void Temp_folder_inside_the_fixture_is_refused() =>
        Assert.Throws<InvalidRequestException>(() => new DotnetTrialRunner(Path.GetPathRoot(Path.GetTempPath())!, _diagnostics.Add));

    private DotnetTrialRunner CreateRunner() => new(_checkout.Root, _diagnostics.Add);

    /// <summary>The edit makes the target test write its process and folder to a marker file, and then wait for ever.</summary>
    private Exercise HangingExercise(out string marker)
    {
        marker = Path.Combine(_checkout.Root, "bin", "marker.txt"); // Build output is ignored, so the exercise stays valid.
        Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        string path = JsonValue.Create(marker).ToJsonString();
        _checkout.Redefine(CheckoutExercise.Group(
            "hang",
            CheckoutExercise.Calculator,
            "decimal eligible = subtotal;",
            "decimal eligible = subtotal; "
            + $"System.IO.File.WriteAllText({path} + \".partial\", System.Environment.ProcessId + \"\\n\" + System.AppContext.BaseDirectory + \"\\n\" "
            + $"+ (System.Environment.GetEnvironmentVariable(\"{SecretName}\") ?? \"absent\")); "
            + $"System.IO.File.Move({path} + \".partial\", {path}, true); "
            + "System.Threading.Thread.Sleep(System.Threading.Timeout.Infinite);"));
        return new ExerciseReader().Read(_checkout.Root);
    }

    private static async Task WaitForFileAsync(string path, Task trial)
    {
        while (!File.Exists(path))
        {
            Assert.False(trial.IsCompleted, "The trial ended before the test ran.");
            await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        }
    }

    private static string SessionOf(string path)
    {
        DirectoryInfo folder = new(path);
        while (!folder.Name.StartsWith(TrialFolders.Prefix, StringComparison.Ordinal))
        {
            folder = folder.Parent!;
        }

        return folder.FullName;
    }

    private static bool IsRunning(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return !process.WaitForExit(TimeSpan.FromSeconds(5));
        }
        catch (ArgumentException)
        {
            return false; // No such process.
        }
    }
}
