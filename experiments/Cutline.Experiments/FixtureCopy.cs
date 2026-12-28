namespace Cutline.Experiments;

/// <summary>A disposable copy of a fixture in the temp folder, committed to its own git repository.</summary>
internal sealed class FixtureCopy : IDisposable
{
    private readonly DirectoryInfo _work = Directory.CreateTempSubdirectory("cutline-bench-");

    private FixtureCopy(string fixture)
    {
        CopyDirectory(fixture, Target);
        Environment = new Dictionary<string, string>
        {
            ["CUTLINE_CACHE_DIR"] = Path.Combine(_work.FullName, "cache"),
            ["GIT_CONFIG_GLOBAL"] = Path.Combine(_work.FullName, "no-such-config"),
            ["GIT_CONFIG_NOSYSTEM"] = "1",
        };
    }

    public string Target => Path.Combine(_work.FullName, "target");

    /// <summary>Keeps the user's git settings and Cutline's real cache out of the experiment.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; }

    public static async Task<FixtureCopy> CreateAsync(string fixture, CancellationToken cancellationToken)
    {
        var copy = new FixtureCopy(fixture);
        try
        {
            foreach (string[] command in new string[][]
            {
                ["git", "init", "-q"],
                ["git", "add", "."],
                ["git", "-c", "user.name=fixture", "-c", "user.email=fixture@example.invalid", "commit", "-q", "-m", "fixture"],
            })
            {
                await BenchTool.RequireAsync(copy.Target, command, copy.Environment, cancellationToken).ConfigureAwait(false);
            }

            return copy;
        }
        catch
        {
            copy.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        // Git marks objects read-only, which blocks deletion on Windows.
        foreach (FileInfo file in _work.EnumerateFiles("*", SearchOption.AllDirectories))
        {
            file.IsReadOnly = false;
        }

        _work.Delete(recursive: true);
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }

        foreach (string directory in Directory.EnumerateDirectories(source).Where(path => Path.GetFileName(path) is not ("bin" or "obj")))
        {
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }
    }
}
