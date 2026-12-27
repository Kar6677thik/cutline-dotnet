using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml.Linq;
using Cutline.Analysis;

namespace Cutline.Experiments;

/// <summary>Writes everything needed to judge or repeat the measurements, next to the raw events.</summary>
internal sealed class Manifest(string source, string results, string command, int seed)
{
    private static readonly string[] HashedInputs =
        ["Directory.Build.props", "Directory.Packages.props", "analysis", "experiments", "fixtures", "global.json", "nuget.config", "src"];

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

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public async Task WriteAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<BenchEvent> events = RawData.Read(results);
        var none = new Dictionary<string, string>();
        CommandResult sdk = await BenchTool.RunAsync(source, ["dotnet", "--version"], none, cancellationToken).ConfigureAwait(false);
        string content = JsonSerializer.Serialize(
            new
            {
                SchemaVersion = 1,
                RunId = Path.GetFileName(Path.TrimEndingDirectorySeparator(results)),
                Command = command,
                Commit = await CommitAsync(none, cancellationToken).ConfigureAwait(false),
                Tree = new
                {
                    Sha256 = TreeHash(),
                    Method = "SHA-256 over '<sha256>  <path>' lines of all files below the inputs, in ordinal path order, without bin, obj and Markdown files",
                    Inputs = HashedInputs,
                },
                StartedAt = events[0].StartedAt,
                FinishedAt = events[^1].StartedAt.AddMilliseconds(events[^1].WallMs),
                Hardware = new
                {
                    Cpu = Machine.CpuModel(),
                    LogicalCores = Environment.ProcessorCount,
                    MemoryGiB = Machine.MemoryGiB(),
                    Shared = "virtual machine shared with other tenants",
                },
                Versions = new
                {
                    OperatingSystem = RuntimeInformation.OSDescription,
                    Architecture = RuntimeInformation.OSArchitecture.ToString(),
                    Runtime = RuntimeInformation.FrameworkDescription,
                    Sdk = sdk.Output.Trim(),
                    Cutline = typeof(RawData).Assembly.GetName().Version!.ToString(3),
                    FixturePackages = XDocument.Load(Path.Combine(source, "fixtures", "storefront", "Directory.Packages.props"))
                        .Descendants("PackageVersion")
                        .ToDictionary(item => item.Attribute("Include")!.Value, item => item.Attribute("Version")!.Value),
                },
                Seeds = new { Base = seed, PerRepetition = "base + repetition number; orders edits, worker budgets and the plain/cutline pair" },
                Workload = new
                {
                    Fixture = "fixtures/storefront",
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
                    Sha256 = Hash(Path.Combine(results, RawData.EventsFile)),
                },
                Errors = events.Where(item => item.Error is not null)
                    .Select(item => new { item.Repetition, item.Sequence, Reason = item.Error }),
                Exclusions = events.Where(item => item.WarmUp)
                    .Select(item => new { item.Repetition, item.Sequence, Reason = "warm-up: builds the copy or creates history" }),
                Limitations,
            },
            Json);
        await File.WriteAllTextAsync(Path.Combine(results, "manifest.json"), content + "\n", cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> CommitAsync(IReadOnlyDictionary<string, string> environment, CancellationToken cancellationToken)
    {
        CommandResult head = await BenchTool
            .RunAsync(source, ["git", "rev-parse", "--verify", "--quiet", "HEAD"], environment, cancellationToken).ConfigureAwait(false);
        if (head.ExitStatus != 0)
        {
            return "uncommitted";
        }

        CommandResult status = await BenchTool
            .RunAsync(source, ["git", "status", "--porcelain"], environment, cancellationToken).ConfigureAwait(false);
        return head.Output.Trim() + (status.Output.Length > 0 ? " with uncommitted changes" : string.Empty);
    }

    private string TreeHash()
    {
        IEnumerable<string> lines = HashedInputs
            .Select(input => Path.Combine(source, input))
            .SelectMany(path => File.Exists(path) ? [path] : Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            .Select(path => (Full: path, Relative: Path.GetRelativePath(source, path).Replace(Path.DirectorySeparatorChar, '/')))
            .Where(file => !file.Relative.Split('/').Any(part => part is "bin" or "obj") && !file.Relative.EndsWith(".md", StringComparison.Ordinal))
            .OrderBy(file => file.Relative, StringComparer.Ordinal)
            .Select(file => $"{Hash(file.Full)}  {file.Relative}\n");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(lines))));
    }

    private static string Hash(string file) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));
}
