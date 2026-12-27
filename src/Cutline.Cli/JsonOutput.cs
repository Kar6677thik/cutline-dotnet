using System.Text.Encodings.Web;
using System.Text.Json;

namespace Cutline.Cli;

/// <summary>One JSON style for every command: indented, line feeds on every platform, readable non-ASCII text.</summary>
internal static class JsonOutput
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serialize<T>(T document) => JsonSerializer.Serialize(document, Options) + "\n";
}
