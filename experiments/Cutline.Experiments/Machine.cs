using System.Globalization;

namespace Cutline.Experiments;

/// <summary>Neutral facts about the machine. Host and user names are never read.</summary>
internal static class Machine
{
    private const string Unknown = "unknown";
    private const double KibibytesPerGibibyte = 1024 * 1024;

    public static double? LoadAverage() => File.Exists("/proc/loadavg")
        ? double.Parse(File.ReadAllText("/proc/loadavg").Split(' ')[0], CultureInfo.InvariantCulture)
        : null;

    public static string CpuModel() => Field("/proc/cpuinfo", "model name") ?? Unknown;

    public static double? MemoryGiB() => Field("/proc/meminfo", "MemTotal") is { } total
        ? Math.Round(double.Parse(total.Split(' ')[0], CultureInfo.InvariantCulture) / KibibytesPerGibibyte, 1)
        : null;

    private static string? Field(string file, string name) => File.Exists(file)
        ? File.ReadLines(file)
            .FirstOrDefault(line => line.StartsWith(name, StringComparison.Ordinal))?
            .Split(':', 2)[1].Trim()
        : null;
}
