using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml.Linq;
using Cutline.Analysis;

namespace Cutline.Experiments;

/// <summary>The facts every result folder needs, whatever was measured: source, machine and versions.</summary>
internal sealed class Provenance(string source)
{
    public const string TreeHashMethod =
        "SHA-256 over '<sha256>  <path>' lines of all files below the inputs, in ordinal path order, without bin, obj and Markdown files";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly Dictionary<string, string> NoVariables = [];

    public static IReadOnlyList<string> HashedInputs { get; } =
        ["Directory.Build.props", "Directory.Packages.props", "analysis", "experiments", "fixtures", "global.json", "nuget.config", "src"];

    public static object Hardware => new
    {
        Cpu = Machine.CpuModel(),
        LogicalCores = Environment.ProcessorCount,
        MemoryGiB = Machine.MemoryGiB(),
        Shared = "virtual machine shared with other tenants",
    };

    public static Task WriteAsync(string results, object manifest, CancellationToken cancellationToken) =>
        File.WriteAllTextAsync(Path.Combine(results, "manifest.json"), JsonSerializer.Serialize(manifest, Json) + "\n", cancellationToken);

    public static string Hash(string file) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));

    public async Task<object> VersionsAsync(string fixture, CancellationToken cancellationToken)
    {
        CommandResult sdk = await BenchTool.RunAsync(source, ["dotnet", "--version"], NoVariables, cancellationToken).ConfigureAwait(false);
        return new
        {
            OperatingSystem = RuntimeInformation.OSDescription,
            Architecture = RuntimeInformation.OSArchitecture.ToString(),
            Runtime = RuntimeInformation.FrameworkDescription,
            Sdk = sdk.Output.Trim(),
            Cutline = typeof(RawData).Assembly.GetName().Version!.ToString(3),
            FixturePackages = XDocument.Load(Path.Combine(source, fixture, "Directory.Packages.props"))
                .Descendants("PackageVersion")
                .ToDictionary(item => item.Attribute("Include")!.Value, item => item.Attribute("Version")!.Value),
        };
    }

    public async Task<string> CommitAsync(CancellationToken cancellationToken)
    {
        CommandResult head = await BenchTool
            .RunAsync(source, ["git", "rev-parse", "--verify", "--quiet", "HEAD"], NoVariables, cancellationToken).ConfigureAwait(false);
        if (head.ExitStatus != 0)
        {
            return "uncommitted";
        }

        CommandResult status = await BenchTool
            .RunAsync(source, ["git", "status", "--porcelain"], NoVariables, cancellationToken).ConfigureAwait(false);
        return head.Output.Trim() + (status.Output.Length > 0 ? " with uncommitted changes" : string.Empty);
    }

    public string TreeHash()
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
}
