using System.Text;
using Cutline.Core.Domain;

namespace Cutline.Trials;

/// <param name="Source">Holds the edited copy of the fixture.</param>
/// <param name="Results">Receives result files.</param>
internal sealed record TrialFolder(string Root, string Source, string Results);

/// <summary>
/// Creates and removes trial folders below one new folder in the temp location. It deletes only what it created, and
/// never looks at folders of other sessions.
/// </summary>
/// <param name="onDiagnostic">Receives the path of a folder that could not be removed.</param>
internal sealed class TrialFolders(Action<string> onDiagnostic) : IDisposable
{
    public const string Prefix = "cutline-whodunit-";

    // Windows keeps files of a killed process locked for a moment.
    private const int DeleteAttempts = 6;
    private static readonly TimeSpan DeletePause = TimeSpan.FromMilliseconds(200);

    private DirectoryInfo? _session;
    private int _count;

    public TrialFolder Create(IReadOnlyDictionary<string, string> files)
    {
        try
        {
            // Readable by the current user only.
            _session ??= Directory.CreateTempSubdirectory(Prefix);
            string root = Path.Combine(_session.FullName, $"t{++_count}");
            var folder = new TrialFolder(root, Path.Combine(root, "source"), Path.Combine(root, "results"));
            Directory.CreateDirectory(folder.Results);
            foreach ((string path, string content) in files)
            {
                string file = Path.Combine(folder.Source, path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }

            return folder;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new EnvironmentFailureException($"A trial copy could not be written to the temp folder: {exception.Message}", exception);
        }
    }

    public void Delete(TrialFolder folder) => Delete(folder.Root);

    public void Dispose()
    {
        if (_session is not null)
        {
            Delete(_session.FullName);
        }
    }

    private void Delete(string path)
    {
        for (int attempt = 1; Directory.Exists(path); attempt++)
        {
            try
            {
                Directory.Delete(path, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (attempt == DeleteAttempts)
                {
                    onDiagnostic($"trial folder '{path}' could not be removed: {exception.Message}");
                    return;
                }

                Thread.Sleep(DeletePause);
            }
        }
    }
}
