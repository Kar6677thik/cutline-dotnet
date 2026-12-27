namespace Cutline.Core.Domain;

/// <summary>An earlier run of the same solution, as recorded in the per-user cache.</summary>
public sealed record PastRun(string RunId, RunOutcome Outcome);

/// <summary>Earlier runs, oldest first. An empty history is normal and never blocks a run.</summary>
/// <param name="Runs">Readable records.</param>
/// <param name="IgnoredRecords">Records of interrupted runs and records that cannot be read.</param>
public sealed record RunHistory(IReadOnlyList<PastRun> Runs, int IgnoredRecords);
