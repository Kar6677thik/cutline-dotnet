namespace Cutline.Core.Domain;

public enum InputMapping
{
    /// <summary>At least one project owns or names the file.</summary>
    Project,

    /// <summary>The file can change the evaluation of any project.</summary>
    Shared,

    /// <summary>Nothing we evaluated claims the file. This is not evidence that it is harmless.</summary>
    Unknown,
}

/// <param name="File">The change.</param>
/// <param name="Mapping">What the change can affect.</param>
/// <param name="Projects">Owning projects in ordinal order; empty unless mapped to a project.</param>
/// <param name="Issue">The fallback reason a shared input causes.</param>
public sealed record ClassifiedInput(
    ChangedFile File,
    InputMapping Mapping,
    IReadOnlyList<string> Projects,
    PlanIssue? Issue = null);

/// <summary>Maps changed files to projects. Shared build inputs win over ownership because their reach is unbounded.</summary>
public sealed class InputClassifier
{
    private const string LockfileName = "packages.lock.json";

    private static readonly HashSet<string> SharedFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".editorconfig",
        ".globalconfig",
        "Directory.Build.rsp",
        "global.json",
        "nuget.config",
    };

    private static readonly string[] SharedExtensions = [".props", ".targets", ".runsettings"];

    private readonly WorkspaceSnapshot _workspace;
    private readonly StringComparer _paths;
    private readonly HashSet<string> _sharedImports;
    private readonly Dictionary<string, List<string>> _projectsByInput;
    private readonly Dictionary<string, List<string>> _projectsByDirectory;

    public InputClassifier(WorkspaceSnapshot workspace, StringComparer pathComparer)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        _workspace = workspace;
        _paths = pathComparer;
        _sharedImports = new HashSet<string>(workspace.SharedImports, pathComparer);
        _projectsByInput = new Dictionary<string, List<string>>(pathComparer);
        _projectsByDirectory = new Dictionary<string, List<string>>(pathComparer);

        foreach (ProjectFacts project in workspace.Projects)
        {
            AddTo(_projectsByDirectory, ParentOf(project.Path) ?? string.Empty, project.Path);
            foreach (string input in project.Inputs)
            {
                AddTo(_projectsByInput, input, project.Path);
            }
        }
    }

    public ClassifiedInput Classify(ChangedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (FindSharedIssue(file) is { } issue)
        {
            return new ClassifiedInput(file, InputMapping.Shared, [], issue);
        }

        // Ownership by folder also covers deleted files, which no longer appear in evaluated items.
        var owners = new SortedSet<string>(StringComparer.Ordinal);
        owners.UnionWith(_projectsByInput.GetValueOrDefault(file.Path, []));
        owners.UnionWith(NearestProjects(file.Path));

        return owners.Count == 0
            ? new ClassifiedInput(file, InputMapping.Unknown, [])
            : new ClassifiedInput(file, InputMapping.Project, [.. owners]);
    }

    private PlanIssue? FindSharedIssue(ChangedFile file)
    {
        string name = file.Path[(file.Path.LastIndexOf('/') + 1)..];
        if (_paths.Equals(file.Path, _workspace.SolutionPath))
        {
            return new PlanIssue(PlanIssueCode.SolutionChanged, file.Path, "the solution's project list changed");
        }

        if (name.Equals(LockfileName, StringComparison.OrdinalIgnoreCase))
        {
            return new PlanIssue(PlanIssueCode.LockfileChanged, file.Path, "resolved package versions changed");
        }

        bool isShared = SharedFileNames.Contains(name)
            || SharedExtensions.Any(extension => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            || _sharedImports.Contains(file.Path);
        return isShared
            ? new PlanIssue(PlanIssueCode.SharedBuildSettingChanged, file.Path, "a shared build setting can affect any project")
            : null;
    }

    private List<string> NearestProjects(string path)
    {
        for (string? directory = ParentOf(path); directory is not null; directory = ParentOf(directory))
        {
            if (_projectsByDirectory.TryGetValue(directory, out List<string>? projects))
            {
                return projects;
            }
        }

        return [];
    }

    /// <summary>The parent folder; empty for the repository root, null above it.</summary>
    private static string? ParentOf(string path)
    {
        if (path.Length == 0)
        {
            return null;
        }

        int slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path[..slash];
    }

    private static void AddTo(Dictionary<string, List<string>> index, string key, string project)
    {
        if (!index.TryGetValue(key, out List<string>? projects))
        {
            index[key] = projects = [];
        }

        projects.Add(project);
    }
}
