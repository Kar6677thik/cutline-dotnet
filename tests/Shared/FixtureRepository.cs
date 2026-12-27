using System.Diagnostics;
using System.Security.Cryptography;

namespace Cutline.Tests.Shared;

/// <summary>
/// A disposable git repository holding a copy of a bundled fixture and one commit. Isolated from the
/// user's git configuration; the bundled fixture itself is never modified.
/// </summary>
internal sealed class FixtureRepository : IDisposable
{
    private static readonly string[] BuildFolders = ["bin", "obj"];
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("cutline-fixture-");

    public FixtureRepository(string fixture = "storefront")
    {
        CopyDirectory(Path.Combine(SourceRoot(), "fixtures", fixture), Root);
        Git("init", "-q", "-b", "main");
        CommitAll("fixture");
        BaseCommit = Git("rev-parse", "HEAD").Trim();
    }

    public string Root => _directory.FullName;

    public string Solution => Path.Combine(Root, "Storefront.slnx");

    public string BaseCommit { get; private set; }

    public void Write(string relativePath, string content)
    {
        string path = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    public void Append(string relativePath, string content) => File.AppendAllText(Path.Combine(Root, relativePath), content);

    public void Replace(string relativePath, string oldText, string newText)
    {
        string path = Path.Combine(Root, relativePath);
        string content = File.ReadAllText(path);
        Assert.Contains(oldText, content, StringComparison.Ordinal);
        File.WriteAllText(path, content.Replace(oldText, newText, StringComparison.Ordinal));
    }

    public void Delete(string relativePath) => File.Delete(Path.Combine(Root, relativePath));

    /// <summary>Makes the current tree the base, so a test can start from a modified fixture.</summary>
    public void Rebase()
    {
        CommitAll("adjusted fixture");
        BaseCommit = Git("rev-parse", "HEAD").Trim();
    }

    public string Git(params string[] arguments)
    {
        var start = new ProcessStartInfo("git", arguments)
        {
            WorkingDirectory = Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment["GIT_CONFIG_GLOBAL"] = Path.Combine(Root, "no-such-config");
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        foreach (string role in new[] { "AUTHOR", "COMMITTER" })
        {
            start.Environment[$"GIT_{role}_NAME"] = "fixture";
            start.Environment[$"GIT_{role}_EMAIL"] = "fixture@example.invalid";
        }

        using Process process = Process.Start(start)!;
        Task<string> error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)}: {error.GetAwaiter().GetResult()}");
        return output;
    }

    /// <summary>Every file and folder, .git included, with content hash and write time.</summary>
    public IReadOnlyList<string> Fingerprint() =>
    [
        .. _directory.EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
            .Select(Describe)
            .Order(StringComparer.Ordinal),
    ];

    private static string Describe(FileSystemInfo entry)
    {
        // Enumeration on Windows returns the times stored in the parent folder, which NTFS may update late. Refresh
        // asks the entry itself, so a change made before the first fingerprint cannot surface in the second one.
        entry.Refresh();
        return entry is FileInfo file
            ? $"{file.FullName} {file.LastWriteTimeUtc:O} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file.FullName)))}"
            : $"{entry.FullName} {entry.LastWriteTimeUtc:O}";
    }

    public void Dispose()
    {
        // Git marks objects read-only, which blocks deletion on Windows.
        foreach (FileInfo file in _directory.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            file.IsReadOnly = false;
        }

        _directory.Delete(recursive: true);
    }

    private static string SourceRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Cutline.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Tests must run from inside the source tree.");
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }

        foreach (string directory in Directory.EnumerateDirectories(source))
        {
            string name = Path.GetFileName(directory);
            if (!BuildFolders.Contains(name))
            {
                CopyDirectory(directory, Path.Combine(destination, name));
            }
        }
    }

    private void CommitAll(string message)
    {
        Git("add", "--all");
        Git("commit", "-q", "-m", message);
    }
}
