using System.Runtime.CompilerServices;
using Cutline.Core.Application;
using Cutline.Core.Domain;
using Microsoft.Build.Locator;

namespace Cutline.MSBuild;

/// <summary>
/// Evaluates a solution with the MSBuild of the SDK its <c>global.json</c> selects. Evaluation can execute code
/// from the solution, so callers must only pass trusted ones.
/// </summary>
public sealed class MsBuildWorkspaceReader(StringComparer pathComparer) : IWorkspaceReader
{
    public Task<WorkspaceSnapshot> ReadAsync(
        string solutionPath,
        string repositoryRoot,
        CancellationToken cancellationToken)
    {
        string fullPath = Path.GetFullPath(solutionPath);
        RegisterMsBuild(Path.GetDirectoryName(fullPath)!);
        return Task.Run(() => Evaluate(fullPath, repositoryRoot, cancellationToken), cancellationToken);
    }

    // Kept apart so that no Microsoft.Build type is loaded before the locator has registered the SDK's copy.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private WorkspaceSnapshot Evaluate(string solutionPath, string repositoryRoot, CancellationToken cancellationToken) =>
        new SolutionEvaluation(solutionPath, repositoryRoot, pathComparer).Run(cancellationToken);

    private static void RegisterMsBuild(string solutionDirectory)
    {
        // Registration is process-wide and one-time: the first solution decides, which is fine for a one-shot tool.
        if (MSBuildLocator.IsRegistered)
        {
            return;
        }

        try
        {
            VisualStudioInstance sdk = MSBuildLocator
                .QueryVisualStudioInstances(new VisualStudioInstanceQueryOptions
                {
                    DiscoveryTypes = DiscoveryType.DotNetSdk,
                    WorkingDirectory = solutionDirectory,
                })
                .FirstOrDefault()
                ?? throw new EnvironmentFailureException("No usable .NET SDK was found for this solution.");
            MSBuildLocator.RegisterInstance(sdk);
        }
        catch (InvalidOperationException exception)
        {
            throw new EnvironmentFailureException($"No usable .NET SDK was found: {exception.Message}", exception);
        }
    }
}
