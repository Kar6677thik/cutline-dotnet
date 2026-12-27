using Cutline.Core.Domain;

namespace Cutline.Core.Application;

/// <param name="RepositoryRoot">Absolute path every repository-relative path is based on.</param>
/// <param name="Changes">Differences between the base commit and the working tree.</param>
public sealed record RepositoryChanges(string RepositoryRoot, ChangeSet Changes);

/// <summary>Reads local changes without altering the working tree, the index or any ref.</summary>
public interface IChangeSource
{
    Task<RepositoryChanges> ReadAsync(string solutionPath, string baseRevision, CancellationToken cancellationToken);
}

/// <summary>Evaluates a solution without building, restoring or writing to it.</summary>
public interface IWorkspaceReader
{
    Task<WorkspaceSnapshot> ReadAsync(string solutionPath, string repositoryRoot, CancellationToken cancellationToken);
}

/// <summary>Runs the solution-level test command and collects what it reports.</summary>
public interface ITestRunner
{
    Task<RunEvidence> RunAsync(RunRequest request, string resultsDirectory, CancellationToken cancellationToken);
}

/// <param name="RunId">Name of the run; later runs sort after earlier ones.</param>
/// <param name="RunDirectory">Folder owned by this run.</param>
/// <param name="ResultsDirectory">Empty folder inside it for raw result files.</param>
public sealed record RunLocation(string RunId, string RunDirectory, string ResultsDirectory);

/// <summary>Per-user storage for runs, outside the target.</summary>
public interface IRunStore
{
    RunHistory ReadHistory(string solutionPath);

    RunLocation Reserve(string solutionPath);

    void Save(RunLocation location, RunReport report);
}
