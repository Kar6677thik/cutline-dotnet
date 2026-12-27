using Cutline.Core.Application;
using Cutline.Core.Domain;

namespace Cutline.MSBuild;

/// <summary>
/// Compares a base commit with the working tree, including staged, unstaged and untracked files. Git refreshes
/// the index while diffing, so every command works on a private copy of it.
/// </summary>
public sealed class GitChangeSource : IChangeSource
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(60);
    private readonly GitClient _git = new(CommandTimeout);

    public async Task<RepositoryChanges> ReadAsync(
        string solutionPath,
        string baseRevision,
        CancellationToken cancellationToken)
    {
        // A leading dash would be read as an option.
        if (string.IsNullOrWhiteSpace(baseRevision) || baseRevision.StartsWith('-'))
        {
            throw new InvalidRequestException($"'{baseRevision}' is not a valid base revision.");
        }

        string directory = Path.GetDirectoryName(Path.GetFullPath(solutionPath))!;
        GitResult upward = await _git
            .RunAsync(directory, ["rev-parse", "--show-cdup"], null, cancellationToken)
            .ConfigureAwait(false);
        if (upward.ExitCode != 0)
        {
            throw new EnvironmentFailureException($"The solution is not in a readable git work tree: {upward.Error.Trim()}");
        }

        // Relative to the solution on purpose: an absolute answer may resolve links or short names and stop matching.
        string root = Path.GetFullPath(Path.Combine(directory, upward.Output.Trim()));

        GitResult commit = await _git
            .RunAsync(root, ["rev-parse", "--verify", "--quiet", baseRevision + "^{commit}"], null, cancellationToken)
            .ConfigureAwait(false);
        if (commit.ExitCode != 0)
        {
            throw new InvalidRequestException($"'{baseRevision}' does not name a commit in this repository.");
        }

        string baseCommit = commit.Output.Trim();
        IReadOnlyList<ChangedFile> files = await ReadFilesAsync(root, baseCommit, cancellationToken).ConfigureAwait(false);
        return new RepositoryChanges(root, new ChangeSet(baseCommit, files));
    }

    private async Task<IReadOnlyList<ChangedFile>> ReadFilesAsync(
        string root,
        string baseCommit,
        CancellationToken cancellationToken)
    {
        string indexPath = await RequireAsync(root, ["rev-parse", "--git-path", "index"], null, cancellationToken)
            .ConfigureAwait(false);
        DirectoryInfo scratch = Directory.CreateTempSubdirectory("cutline-index-");
        try
        {
            string privateIndex = Path.Combine(scratch.FullName, "index");
            string realIndex = Path.GetFullPath(Path.Combine(root, indexPath.Trim()));
            if (File.Exists(realIndex))
            {
                File.Copy(realIndex, privateIndex);
            }

            string tracked = await RequireAsync(
                root,
                [
                    "diff", "--name-status", "-z", "--no-renames", "--no-ext-diff", "--no-textconv",
                    "--ignore-submodules=none", baseCommit, "--",
                ],
                privateIndex,
                cancellationToken).ConfigureAwait(false);
            string untracked = await RequireAsync(
                root,
                ["ls-files", "--others", "--exclude-standard", "-z"],
                privateIndex,
                cancellationToken).ConfigureAwait(false);

            // A file removed from the index but still on disk appears in both lists; the diff entry wins.
            var files = ParseNameStatus(tracked).ToDictionary(file => file.Path, StringComparer.Ordinal);
            foreach (string path in untracked.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                files.TryAdd(path, new ChangedFile(path, ChangeKind.Untracked));
            }

            return [.. files.Values];
        }
        finally
        {
            scratch.Delete(recursive: true);
        }
    }

    private static IEnumerable<ChangedFile> ParseNameStatus(string output)
    {
        string[] fields = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (int index = 0; index + 1 < fields.Length; index += 2)
        {
            ChangeKind kind = fields[index][0] switch
            {
                'A' => ChangeKind.Added,
                'D' => ChangeKind.Deleted,
                _ => ChangeKind.Modified, // Type changes and unmerged files also differ from the base.
            };
            yield return new ChangedFile(fields[index + 1], kind);
        }
    }

    private async Task<string> RequireAsync(
        string root,
        string[] arguments,
        string? indexFile,
        CancellationToken cancellationToken)
    {
        GitResult result = await _git.RunAsync(root, arguments, indexFile, cancellationToken).ConfigureAwait(false);
        return result.ExitCode == 0
            ? result.Output
            : throw new EnvironmentFailureException($"git {arguments[0]} failed: {result.Error.Trim()}");
    }
}
