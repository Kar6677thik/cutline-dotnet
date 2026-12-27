namespace Cutline.MSBuild;

/// <summary>Converts between absolute paths and the repository-relative, forward-slash paths the domain uses.</summary>
internal sealed class RepositoryPaths(string root)
{
    public string Root { get; } = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

    public string ToRelative(string fullPath) =>
        Path.GetRelativePath(Root, fullPath).Replace(Path.DirectorySeparatorChar, '/');

    public bool Contains(string fullPath)
    {
        string relative = Path.GetRelativePath(Root, fullPath);
        return !Path.IsPathRooted(relative)
            && relative != ".."
            && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    /// <summary>Shortens tool messages so they do not repeat machine-specific paths.</summary>
    public string Redact(string message) => message
        .Replace(Root + Path.DirectorySeparatorChar, string.Empty, StringComparison.OrdinalIgnoreCase)
        .ReplaceLineEndings(" ");
}
