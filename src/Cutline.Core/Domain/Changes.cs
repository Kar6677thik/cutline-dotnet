namespace Cutline.Core.Domain;

public enum ChangeKind
{
    Added,
    Modified,
    Deleted,
    Untracked,
}

/// <param name="Path">Repository-relative path with forward slashes.</param>
/// <param name="Kind">How the working tree differs from the base commit.</param>
public sealed record ChangedFile(string Path, ChangeKind Kind);

/// <summary>Working-tree differences from one resolved commit, including untracked files.</summary>
public sealed record ChangeSet(string BaseCommit, IReadOnlyList<ChangedFile> Files);
