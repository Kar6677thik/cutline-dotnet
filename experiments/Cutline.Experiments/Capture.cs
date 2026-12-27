using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using Cutline.Analysis;

namespace Cutline.Experiments;

/// <summary>
/// One independent repetition: a fresh copy of the fixture, all edits in a seeded order, every worker budget, and
/// Cutline next to the plain command. Commands never overlap.
/// </summary>
internal sealed class Capture(string tool, string fixture, string results, int repetition, int seed)
{
    /// <summary>One, two, and enough workers for all three suites at once, which is what the default gives here.</summary>
    public static IReadOnlyList<int> WorkerBudgets { get; } = [1, 2, 3];

    private const int BuildWorkers = 2;
    private const string WarmUpScenario = "warm-up";
    private const string SolutionName = "Storefront.slnx";

    private readonly Random _random = new(seed + repetition);
    private int _sequence;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        DirectoryInfo work = Directory.CreateTempSubdirectory("cutline-bench-");
        try
        {
            string target = Path.Combine(work.FullName, "target");
            CopyDirectory(fixture, target);
            var environment = new Dictionary<string, string>
            {
                ["CUTLINE_CACHE_DIR"] = Path.Combine(work.FullName, "cache"),
                ["GIT_CONFIG_GLOBAL"] = Path.Combine(work.FullName, "no-such-config"),
                ["GIT_CONFIG_NOSYSTEM"] = "1",
            };
            var session = new Session(target, environment, cancellationToken);
            foreach (string[] command in new string[][]
            {
                ["git", "init", "-q"],
                ["git", "add", "."],
                ["git", "-c", "user.name=fixture", "-c", "user.email=fixture@example.invalid", "commit", "-q", "-m", "fixture"],
            })
            {
                await BenchTool.RequireAsync(target, command, environment, cancellationToken).ConfigureAwait(false);
            }

            await RecordAsync(session, WarmUpScenario, BuildWorkers, EventKind.Build, true, 0, BuildCommand).ConfigureAwait(false);
            foreach (int workers in Shuffle(WorkerBudgets))
            {
                await RecordAsync(session, WarmUpScenario, workers, EventKind.Cutline, true, 0, CutlineCommand(workers)).ConfigureAwait(false);
            }

            foreach (Scenario scenario in Shuffle(Scenario.All))
            {
                await RunScenarioAsync(session, scenario).ConfigureAwait(false);
            }
        }
        finally
        {
            // Git marks objects read-only, which blocks deletion on Windows.
            foreach (FileInfo file in work.EnumerateFiles("*", SearchOption.AllDirectories))
            {
                file.IsReadOnly = false;
            }

            work.Delete(recursive: true);
        }
    }

    private static string[] BuildCommand =>
        ["dotnet", "build", SolutionName, "--nologo", "-v", "q", string.Create(CultureInfo.InvariantCulture, $"-m:{BuildWorkers}")];

    private string[] PlanCommand => ["dotnet", tool, "plan", "--solution", SolutionName, "--base", "HEAD", "--json"];

    private static string[] PlainCommand(int workers) =>
        ["dotnet", "test", SolutionName, "--no-build", string.Create(CultureInfo.InvariantCulture, $"-m:{workers}")];

    private string[] CutlineCommand(int workers) =>
    [
        "dotnet", tool, "run", "--solution", SolutionName, "--json", "--",
        "--no-build", string.Create(CultureInfo.InvariantCulture, $"-m:{workers}"),
    ];

    private async Task RunScenarioAsync(Session session, Scenario scenario)
    {
        string file = Path.Combine(session.Target, scenario.File);
        string original = await File.ReadAllTextAsync(file, session.CancellationToken).ConfigureAwait(false);
        if (!original.Contains(scenario.OldText, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Scenario {scenario.Name} no longer matches {scenario.File}.");
        }

        await File.WriteAllTextAsync(
            file, original.Replace(scenario.OldText, scenario.NewText, StringComparison.Ordinal), session.CancellationToken).ConfigureAwait(false);
        await RecordAsync(session, scenario.Name, BuildWorkers, EventKind.Build, false, 0, BuildCommand).ConfigureAwait(false);
        await RecordAsync(session, scenario.Name, 1, EventKind.Plan, false, 0, PlanCommand).ConfigureAwait(false);
        foreach (int workers in Shuffle(WorkerBudgets))
        {
            foreach (EventKind kind in Shuffle([EventKind.Plain, EventKind.Cutline]))
            {
                string[] command = kind == EventKind.Plain ? PlainCommand(workers) : CutlineCommand(workers);
                await RecordAsync(session, scenario.Name, workers, kind, false, scenario.ExpectedExitStatus, command).ConfigureAwait(false);
            }
        }

        await File.WriteAllTextAsync(file, original, session.CancellationToken).ConfigureAwait(false);
    }

    private async Task RecordAsync(
        Session session,
        string scenario,
        int workers,
        EventKind kind,
        bool warmUp,
        int expectedExitStatus,
        string[] command)
    {
        double? load = Machine.LoadAverage();
        CommandResult result = await BenchTool
            .RunAsync(session.Target, command, session.Environment, session.CancellationToken)
            .ConfigureAwait(false);
        var item = new BenchEvent(
            repetition,
            ++_sequence,
            scenario,
            workers,
            kind,
            warmUp,
            result.StartedAt,
            Math.Round(result.Elapsed.TotalMilliseconds, 1),
            result.ExitStatus,
            expectedExitStatus,
            load,
            kind == EventKind.Cutline ? CutlineOutput.ReadRun(result.Output) : null,
            kind == EventKind.Plan ? CutlineOutput.ReadPlan(result.Output, DeclaredOrder(session.Target)) : null);
        RawData.Append(results, item);
        Console.Out.WriteLine($"{repetition}.{_sequence} {scenario} {kind} -m:{workers} {item.WallMs} ms, {item.Error ?? "ok"}");
    }

    private static List<string> DeclaredOrder(string target) =>
    [
        .. XDocument.Load(Path.Combine(target, SolutionName)).Descendants("Project")
            .Select(project => project.Attribute("Path")!.Value),
    ];

    private T[] Shuffle<T>(IEnumerable<T> items)
    {
        T[] shuffled = [.. items];
        _random.Shuffle(shuffled);
        return shuffled;
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }

        foreach (string directory in Directory.EnumerateDirectories(source).Where(path => Path.GetFileName(path) is not ("bin" or "obj")))
        {
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }
    }

    private sealed record Session(string Target, IReadOnlyDictionary<string, string> Environment, CancellationToken CancellationToken);
}

/// <summary>Takes what the experiment needs out of Cutline's JSON and leaves machine-specific paths behind.</summary>
internal static class CutlineOutput
{
    public static RunFacts? ReadRun(string output)
    {
        if (Parse(output) is not { } run)
        {
            return null;
        }

        return new RunFacts(
            run.GetProperty("outcome").GetString()!,
            run.GetProperty("completeness").GetString()!,
            run.GetProperty("startedAt").GetDateTimeOffset(),
            run.GetProperty("finishedAt").GetDateTimeOffset(),
            Math.Round(run.GetProperty("diagnosticMs").GetDouble(), 1),
            [.. run.GetProperty("issues").EnumerateArray().Select(issue => issue.GetProperty("code").GetString()!)],
            [
                .. run.GetProperty("suites").EnumerateArray().Select(suite => new SuiteTiming(
                    suite.GetProperty("project").GetString()!,
                    suite.GetProperty("runId").ValueKind == JsonValueKind.Null ? null : suite.GetProperty("runId").GetGuid(),
                    Time(suite, "startedAt"),
                    Time(suite, "finishedAt"),
                    [
                        .. suite.GetProperty("tests").EnumerateArray().Select(test => new TestFacts(
                            test.GetProperty("id").GetString()!,
                            test.GetProperty("name").GetString()!,
                            test.GetProperty("outcome").GetString()!,
                            test.GetProperty("durationMs").ValueKind == JsonValueKind.Null ? null : test.GetProperty("durationMs").GetDouble(),
                            Time(test, "startedAt"),
                            Time(test, "finishedAt"))),
                    ])),
            ]);
    }

    public static PlanFacts? ReadPlan(string output, IReadOnlyList<string> declaredOrder)
    {
        if (Parse(output) is not { } plan)
        {
            return null;
        }

        var distances = plan.GetProperty("tests").EnumerateArray().ToDictionary(
            test => test.GetProperty("project").GetString()!,
            test => test.GetProperty("evidence") is { ValueKind: JsonValueKind.Object } evidence
                ? evidence.GetProperty("distance").GetInt32()
                : (int?)null);
        return new PlanFacts(plan.GetProperty("mode").GetString()!, [.. declaredOrder.Where(distances.ContainsKey)], distances);
    }

    private static DateTimeOffset? Time(JsonElement item, string property) =>
        item.GetProperty("timing") is { ValueKind: JsonValueKind.Object } timing ? timing.GetProperty(property).GetDateTimeOffset() : null;

    // No output means the command failed before it could report; the event records that as an error.
    private static JsonElement? Parse(string output) => output.Length == 0 ? null : JsonDocument.Parse(output).RootElement;
}
