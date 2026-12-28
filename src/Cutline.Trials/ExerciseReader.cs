using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cutline.Core.Application;
using Cutline.Core.Domain;

namespace Cutline.Trials;

/// <summary>
/// Reads an exercise into memory after checking that the folder holds exactly the files its manifest lists. Trials are
/// written from memory, so nothing that happens to the folder later can change what is tested.
/// </summary>
public sealed class ExerciseReader : IExerciseSource
{
    private const int LargestFile = 256 * 1024;
    private const string SdkFile = "global.json";
    private const string GitFolder = ".git";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public Exercise Read(string fixtureDirectory)
    {
        var root = new DirectoryInfo(fixtureDirectory);
        if (!root.Exists)
        {
            throw new InvalidRequestException($"'{fixtureDirectory}' is not a folder.");
        }

        return Guard(() => ReadFrom(root));
    }

    public string Fingerprint(string fixtureDirectory) => Guard(() =>
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (FileSystemInfo entry in Walk(new DirectoryInfo(fixtureDirectory), _ => true).OrderBy(entry => entry.FullName, StringComparer.Ordinal))
        {
            // Enumeration on Windows returns the times stored in the parent folder, which NTFS may update late. A stale
            // time could raise a false alarm or hide a real change, so ask the entry itself.
            entry.Refresh();
            string content = entry is FileInfo { LinkTarget: null } file
                ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file.FullName)))
                : entry.LinkTarget ?? string.Empty;
            string time = entry.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture);
            hash.AppendData(Encoding.UTF8.GetBytes($"{entry.FullName}\0{time}\0{content}\n"));
        }

        return Convert.ToHexString(hash.GetHashAndReset());
    });

    private static Exercise ReadFrom(DirectoryInfo root)
    {
        // Links are looked for before anything is opened, so that no check reads a file outside the fixture.
        Reject(root.LinkTarget is not null, "the fixture folder is a link.");
        FileSystemInfo[] entries = [.. Walk(root, folder => !IsIgnored(root, folder)).Where(entry => entry is not DirectoryInfo folder || !IsIgnored(root, folder))];
        if (entries.FirstOrDefault(entry => entry.LinkTarget is not null) is { } link)
        {
            Reject(true, $"'{RelativePath(root, link)}' is a link.");
        }

        Dictionary<string, FileInfo> found = entries.OfType<FileInfo>().ToDictionary(file => RelativePath(root, file), StringComparer.Ordinal);
        Reject(!found.Remove(ExerciseManifest.FileName, out FileInfo? manifestFile), $"it has no {ExerciseManifest.FileName}.");
        var manifest = ExerciseManifest.Parse(Decode(ExerciseManifest.FileName, ReadBytes(ExerciseManifest.FileName, manifestFile!)));

        foreach (string path in manifest.Baseline.Keys)
        {
            Reject(!Exercise.IsPortablePath(path), $"'{path}' is not a portable path inside the fixture.");
            Reject(!found.ContainsKey(path), $"baseline file '{path}' is missing.");
        }

        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string path, FileInfo file) in found)
        {
            Reject(!manifest.Baseline.TryGetValue(path, out string? expected), $"'{path}' is not in the baseline.");
            byte[] content = ReadBytes(path, file);
            Reject(
                Convert.ToHexStringLower(SHA256.HashData(content)) != expected,
                $"'{path}' does not match the hash in the baseline.");
            files[path] = Decode(path, content);
        }

        CheckSdk(manifest.Sdk, files);
        return new Exercise(manifest.Exercise, manifest.Solution, manifest.Sdk, manifest.Seed, manifest.Target, manifest.Groups, files);
    }

    private static void CheckSdk(string sdk, Dictionary<string, string> files)
    {
        Reject(!files.TryGetValue(SdkFile, out string? content), $"the baseline has no {SdkFile}.");
        bool matches;
        try
        {
            using var document = JsonDocument.Parse(content!);
            matches = document.RootElement is { ValueKind: JsonValueKind.Object } settings
                && settings.TryGetProperty("sdk", out JsonElement section)
                && section.ValueKind == JsonValueKind.Object
                && HasText(section, "version", sdk)
                && HasText(section, "rollForward", "disable");
        }
        catch (JsonException)
        {
            matches = false; // Reported below; the reason does not matter to the user.
        }

        Reject(!matches, $"{SdkFile} must fix SDK '{sdk}' with rollForward 'disable'.");
    }

    private static bool HasText(JsonElement item, string property, string expected) =>
        item.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String && value.GetString() == expected;

    /// <summary>Lists everything below a folder without following links.</summary>
    private static IEnumerable<FileSystemInfo> Walk(DirectoryInfo folder, Func<DirectoryInfo, bool> enter)
    {
        foreach (FileSystemInfo entry in folder.EnumerateFileSystemInfos())
        {
            yield return entry;
            if (entry is DirectoryInfo { LinkTarget: null } child && enter(child))
            {
                foreach (FileSystemInfo inner in Walk(child, enter))
                {
                    yield return inner;
                }
            }
        }
    }

    // Build output is never copied. Git state is not part of an exercise.
    private static bool IsIgnored(DirectoryInfo root, DirectoryInfo folder) =>
        folder.LinkTarget is null
        && (folder.Name is "bin" or "obj" || (folder.Name == GitFolder && folder.Parent!.FullName == root.FullName));

    private static string RelativePath(DirectoryInfo root, FileSystemInfo entry) =>
        Path.GetRelativePath(root.FullName, entry.FullName).Replace(Path.DirectorySeparatorChar, '/');

    private static byte[] ReadBytes(string path, FileInfo file)
    {
        Reject(file.Length > LargestFile, $"'{path}' is larger than {LargestFile / 1024} KiB.");
        return File.ReadAllBytes(file.FullName);
    }

    private static string Decode(string path, byte[] content)
    {
        try
        {
            return Utf8.GetString(content);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidRequestException($"The exercise is rejected: '{path}' is not UTF-8 text.", exception);
        }
    }

    private static void Reject(bool broken, string problem)
    {
        if (broken)
        {
            throw new InvalidRequestException($"The exercise is rejected: {problem}");
        }
    }

    private static T Guard<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new EnvironmentFailureException($"The fixture cannot be read: {exception.Message}", exception);
        }
    }
}
