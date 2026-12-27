using Cutline.Core.Domain;

namespace Cutline.Core.Tests;

/// <summary>Builds run evidence. Time is given in seconds after a fixed start; the command runs from 0 to 100.</summary>
internal static class Runs
{
    public static readonly DateTimeOffset Zero = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public static readonly string[] Command = ["dotnet", "test", "App.slnx"];

    public static TimeInterval Span(double start, double finish) =>
        TimeInterval.Create(Zero.AddSeconds(start), Zero.AddSeconds(finish))!;

    public static ReportedTest Test(string project, string name, TestOutcome outcome = TestOutcome.Passed, TimeInterval? interval = null) =>
        new($"id-{name}", name, outcome, $"tests/{project}/bin/Debug/net10.0/{project}.dll", TimeSpan.FromMilliseconds(1), interval);

    public static ResultFile File(string name, params ReportedTest[] tests) => new(name, Guid.NewGuid(), Span(10, 20), tests, []);

    public static RunEvidence Evidence(int exitStatus, params ResultFile[] files) => new(Command, exitStatus, Span(0, 100), files);

    public static DeclaredTestProjects Declared(params string[] names) => new([.. names.Select(Graphs.TestPath)], null);
}
