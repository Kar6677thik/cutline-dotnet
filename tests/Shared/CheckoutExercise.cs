using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cutline.Tests.Shared;

/// <summary>A copy of the checkout exercise that a test can turn into another valid exercise, or into an invalid one.</summary>
internal sealed class CheckoutExercise : IDisposable
{
    public const string ManifestName = "whodunit.json";
    public const string Calculator = "src/Checkout/CheckoutCalculator.cs";
    public const string Rates = "src/Checkout/Rates.cs";

    private const string Threshold = "FreeShippingThreshold = 85.00m";

    public FixtureRepository Repository { get; } = new("checkout");

    public string Root => Repository.Root;

    public void Dispose() => Repository.Dispose();

    public static JsonObject Group(string id, string file, string oldText, string newText) => new()
    {
        ["id"] = id,
        ["title"] = $"Title of {id}",
        ["edits"] = new JsonArray(new JsonObject
        {
            ["name"] = $"edit of {id}",
            ["file"] = file,
            ["oldText"] = oldText,
            ["newText"] = newText,
        }),
    };

    /// <summary>An edit that reproduces the target failure alone.</summary>
    public static JsonObject Culprit(string id = "culprit") => Group(id, Rates, Threshold, "FreeShippingThreshold = 105.00m");

    /// <summary>Replaces the groups and accepts the current files as the new baseline.</summary>
    public void Redefine(params JsonObject[] groups)
    {
        ChangeManifest(manifest =>
        {
            manifest["groups"] = new JsonArray(groups);
            var baseline = new JsonObject();
            foreach (string path in Repository.Git("ls-files", "--cached", "--others", "--exclude-standard").Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                if (path != ManifestName)
                {
                    baseline[path] = Hash(path);
                }
            }

            manifest["baseline"] = baseline;
        });
        Repository.Rebase();
    }

    public void ChangeManifest(Action<JsonObject> change)
    {
        string path = Path.Combine(Root, ManifestName);
        JsonObject manifest = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        change(manifest);
        File.WriteAllText(path, manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    public string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(Root, path))));
}
