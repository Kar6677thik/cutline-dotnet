using Cutline.Core.Domain;
using Microsoft.Build.Construction;
using Microsoft.Build.Definition;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Exceptions;
using Microsoft.Build.Graph;

namespace Cutline.MSBuild;

/// <summary>One evaluation of one solution. Evaluates in sequence to stay inside a small resource envelope.</summary>
internal sealed class SolutionEvaluation(string solutionPath, string repositoryRoot, StringComparer pathComparer)
{
    private const int EvaluationParallelism = 1;

    private readonly RepositoryPaths _paths = new(repositoryRoot);
    private readonly List<PlanIssue> _issues = [];
    private readonly List<UnknownProject> _unknownProjects = [];

    public WorkspaceSnapshot Run(CancellationToken cancellationToken)
    {
        // Owns every evaluated project, so it must outlive the reads below.
        using var collection = new ProjectCollection();
        string[] solutionProjects = ReadSolution();
        IReadOnlyList<Project> evaluated = EvaluateGraph(solutionProjects, collection, cancellationToken)
            ?? EvaluateSeparately(solutionProjects, collection, cancellationToken);

        var inSolution = new HashSet<string>(solutionProjects, pathComparer);
        var sharedImports = new SortedSet<string>(StringComparer.Ordinal);
        var facts = new List<ProjectFacts>();
        foreach (IGrouping<string, Project> variants in evaluated.GroupBy(project => project.FullPath, pathComparer))
        {
            var reader = new ProjectReader([.. variants], _paths);
            facts.Add(reader.ReadFacts(inSolution.Contains(variants.Key)));
            sharedImports.UnionWith(reader.RepositoryImports);
            _issues.AddRange(reader.FindIssues());
        }

        return new WorkspaceSnapshot(
            _paths.ToRelative(solutionPath),
            [.. facts.OrderBy(project => project.Path, StringComparer.Ordinal)],
            sharedImports,
            _unknownProjects,
            _issues);
    }

    private string[] ReadSolution()
    {
        try
        {
            return
            [
                .. SolutionFile.Parse(solutionPath).ProjectsInOrder
                    .Where(project => project.ProjectType != SolutionProjectType.SolutionFolder)
                    .Select(project => Path.GetFullPath(project.AbsolutePath))
                    .Distinct(pathComparer),
            ];
        }
        catch (InvalidProjectFileException exception)
        {
            // Without a project list there is nothing to fall back to.
            throw new EnvironmentFailureException(
                $"The solution could not be read: {_paths.Redact(exception.BaseMessage)}", exception);
        }
    }

    /// <summary>Evaluates the reference closure, or returns null when the graph cannot be constructed.</summary>
    private List<Project>? EvaluateGraph(
        string[] solutionProjects,
        ProjectCollection collection,
        CancellationToken cancellationToken)
    {
        var evaluated = new List<Project>();
        try
        {
            _ = new ProjectGraph(
                solutionProjects.Select(path => new ProjectGraphEntryPoint(path, SolutionProperties())),
                collection,
                (path, properties, owner) =>
                {
                    Project project = Load(path, properties, owner);
                    lock (evaluated)
                    {
                        evaluated.Add(project);
                    }

                    return project.CreateProjectInstance();
                },
                EvaluationParallelism,
                cancellationToken);
            return evaluated;
        }
        catch (Exception exception) when (cancellationToken.IsCancellationRequested)
        {
            // The graph may wrap cancellation in its own exceptions; it must not be mistaken for a broken solution.
            throw new OperationCanceledException("Evaluation was cancelled.", exception, cancellationToken);
        }
        catch (Exception exception) when (IsGraphFailure(exception))
        {
            Exception cause = exception is AggregateException aggregate
                ? aggregate.Flatten().InnerExceptions[0]
                : exception;
            _issues.Add(new PlanIssue(
                PlanIssueCode.GraphEvaluationFailed,
                _paths.ToRelative(solutionPath),
                _paths.Redact(cause.Message)));
            return null;
        }
    }

    /// <summary>Recovers what can be known about each project when the graph as a whole is unusable.</summary>
    private List<Project> EvaluateSeparately(
        string[] solutionProjects,
        ProjectCollection collection,
        CancellationToken cancellationToken)
    {
        var evaluated = new List<Project>();
        collection.UnloadAllProjects();
        foreach (string path in solutionProjects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                evaluated.Add(Load(path, SolutionProperties(), collection));
            }
            catch (Exception exception) when (exception is InvalidProjectFileException or IOException)
            {
                string relative = _paths.ToRelative(path);
                string detail = _paths.Redact(exception.Message);
                _unknownProjects.Add(new UnknownProject(relative, $"evaluation failed: {detail}"));
                _issues.Add(new PlanIssue(PlanIssueCode.ProjectEvaluationFailed, relative, detail));
            }
        }

        return evaluated;
    }

    private static Project Load(string path, IDictionary<string, string> properties, ProjectCollection collection) =>
        Project.FromFile(path, new ProjectOptions
        {
            GlobalProperties = properties,
            ProjectCollection = collection,

            // A repeated import is evaluated once; recording it keeps it apart from one whose condition was false.
            LoadSettings = ProjectLoadSettings.RecordDuplicateButNotCircularImports,
        });

    private static bool IsGraphFailure(Exception exception) => exception switch
    {
        AggregateException aggregate => aggregate.Flatten().InnerExceptions.All(IsGraphFailure),
        InvalidProjectFileException or CircularDependencyException or InvalidOperationException or IOException => true,
        _ => false,
    };

    // A solution build defines these for every project, and shared imports commonly use them.
    private Dictionary<string, string> SolutionProperties() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["SolutionDir"] = Path.GetDirectoryName(solutionPath)! + Path.DirectorySeparatorChar,
        ["SolutionPath"] = solutionPath,
        ["SolutionFileName"] = Path.GetFileName(solutionPath),
        ["SolutionName"] = Path.GetFileNameWithoutExtension(solutionPath),
        ["SolutionExt"] = Path.GetExtension(solutionPath),
    };
}
