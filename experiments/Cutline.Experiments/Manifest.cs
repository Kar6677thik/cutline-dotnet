using Cutline.Analysis;

namespace Cutline.Experiments;

/// <summary>Writes everything needed to judge or repeat the measurements, next to the raw events.</summary>
internal sealed class Manifest(string source, string results, string command, int seed)
{
    private const string Fixture = "fixtures/storefront";

    private static readonly string[] Limitations =
    [
        "The fixture has three test projects with four tests. Process start and discovery dominate every suite, so the results do not carry over to larger solutions.",
        "The machine is virtual and shared with other tenants. Their load is visible in loadAverage and is part of the spread.",
        "Build servers are off for every command, which makes each command slower than on a developer machine.",
        "Suite and test timestamps come from TRX files and are written by the test platform; a suite interval includes test-host start and discovery.",
        "Replays keep the measured duration of a suite whatever runs beside it. They are not live measurements of an order.",
        "Four edits were chosen by hand, one passing and one failure per production project. Results pooled over them depend on that choice.",
        "The history a policy sees is this experiment's own sequence of edits, not the history of a real project.",
    ];

    public async Task WriteAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<BenchEvent> events = RawData.Read(results);
        var provenance = new Provenance(source);
        await Provenance.WriteAsync(
            results,
            new
            {
                SchemaVersion = 1,
                RunId = Path.GetFileName(Path.TrimEndingDirectorySeparator(results)),
                Command = command,
                Commit = await provenance.CommitAsync(cancellationToken).ConfigureAwait(false),
                Tree = new
                {
                    Sha256 = provenance.TreeHash(),
                    Method = Provenance.TreeHashMethod,
                    Inputs = Provenance.HashedInputs,
                },
                StartedAt = events[0].StartedAt,
                FinishedAt = events[^1].StartedAt.AddMilliseconds(events[^1].WallMs),
                Provenance.Hardware,
                Versions = await provenance.VersionsAsync(Fixture, cancellationToken).ConfigureAwait(false),
                Seeds = new { Base = seed, PerRepetition = "base + repetition number; orders edits, worker budgets and the plain/cutline pair" },
                Workload = new
                {
                    Fixture,
                    Repetitions = events.Select(item => item.Repetition).Distinct().Count(),
                    WorkerBudgets = Capture.WorkerBudgets,
                    Scenarios = Scenario.All,
                    Baseline = "plain 'dotnet test --no-build' with the same -m value",
                    Environment = BenchTool.Conditions,
                },
                RawEvents = new
                {
                    File = RawData.EventsFile,
                    Count = events.Count,
                    Sha256 = Provenance.Hash(Path.Combine(results, RawData.EventsFile)),
                },
                Errors = events.Where(item => item.Error is not null)
                    .Select(item => new { item.Repetition, item.Sequence, Reason = item.Error }),
                Exclusions = events.Where(item => item.WarmUp)
                    .Select(item => new { item.Repetition, item.Sequence, Reason = "warm-up: builds the copy or creates history" }),
                Limitations,
            },
            cancellationToken).ConfigureAwait(false);
    }
}
