using System.Text.Json;

namespace Cutline.Cli;

/// <summary>One spelling for enum values in text and JSON, so a reader can search either for the other.</summary>
internal static class Labels
{
    public static string Of<T>(T value)
        where T : struct, Enum => JsonNamingPolicy.KebabCaseLower.ConvertName(value.ToString());
}
