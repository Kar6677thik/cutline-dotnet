using Cutline.Core.Domain;

namespace Cutline.Core.Application;

/// <param name="SolutionPath">Absolute path of the solution file.</param>
/// <param name="BaseRevision">Any revision git can resolve to a commit.</param>
public sealed record PlanRequest(string SolutionPath, string BaseRevision);

/// <summary>Builds a test plan. Runs no tests.</summary>
public sealed class PlanTests(IChangeSource changes, IWorkspaceReader workspaces, TestPlanner planner)
{
    public async Task<TestPlan> ExecuteAsync(PlanRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Git goes first: a bad revision is cheap to detect, evaluation is not.
        RepositoryChanges repository = await changes
            .ReadAsync(request.SolutionPath, request.BaseRevision, cancellationToken)
            .ConfigureAwait(false);
        WorkspaceSnapshot workspace = await workspaces
            .ReadAsync(request.SolutionPath, repository.RepositoryRoot, cancellationToken)
            .ConfigureAwait(false);
        return planner.Create(workspace, repository.Changes);
    }
}
