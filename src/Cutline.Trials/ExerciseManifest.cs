using System.Text.Json;
using Cutline.Core.Domain;

namespace Cutline.Trials;

/// <summary>
/// The file format of an exercise. Every field is required and no other field is accepted, so a manifest cannot carry
/// anything that Cutline does not check. It has no place for a command on purpose.
/// </summary>
internal sealed record ExerciseManifest(
    int SchemaVersion,
    string Exercise,
    string Solution,
    string Sdk,
    int Seed,
    IReadOnlyDictionary<string, string> Baseline,
    TargetFailure Target,
    IReadOnlyList<EditGroup> Groups)
{
    public const string FileName = "whodunit.json";

    private const int SupportedVersion = 1;

    // Strict: case-sensitive, no unknown, missing, repeated or null values.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Strict)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static ExerciseManifest Parse(string content)
    {
        try
        {
            ExerciseManifest manifest = JsonSerializer.Deserialize<ExerciseManifest>(content, Json)
                ?? throw new InvalidRequestException($"The exercise is rejected: {FileName} is empty.");
            return manifest.SchemaVersion == SupportedVersion && !HasNull(manifest)
                ? manifest
                : throw new InvalidRequestException(
                    $"The exercise is rejected: {FileName} needs schemaVersion {SupportedVersion} and no null values.");
        }
        catch (JsonException exception)
        {
            throw new InvalidRequestException(
                $"The exercise is rejected: {FileName} is not a valid manifest: {exception.Message.ReplaceLineEndings(" ")}", exception);
        }
    }

    // The serializer checks properties, but not the elements of lists and dictionaries.
    private static bool HasNull(ExerciseManifest manifest) =>
        manifest.Baseline.Values.Any(value => value is null)
        || manifest.Groups.Any(group => group is null || group.Edits.Any(edit => edit is null));
}
