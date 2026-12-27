namespace Cutline.Experiments;

/// <summary>A small, realistic edit of production code in the fixture.</summary>
/// <param name="Name">Label in the raw data.</param>
/// <param name="File">Edited file.</param>
/// <param name="OldText">Text to replace; it must exist.</param>
/// <param name="NewText">Replacement.</param>
/// <param name="ExpectedExitStatus">Exit status of <c>dotnet test</c> with this edit.</param>
/// <param name="Effect">Which tests it breaks, for the manifest.</param>
internal sealed record Scenario(string Name, string File, string OldText, string NewText, int ExpectedExitStatus, string Effect)
{
    /// <summary>Declared here and not chosen after the fact: one passing edit, and one failure per production project.</summary>
    public static IReadOnlyList<Scenario> All { get; } =
    [
        new("passing", "src/Catalog/PriceList.cs", "namespace Catalog;", "// A harmless edit.\nnamespace Catalog;", 0, "none"),
        new("catalog-price", "src/Catalog/PriceList.cs", "12.50m", "12.75m", 1, "Catalog.Tests and Api.Tests"),
        new("identity-rule", "src/Identity/AccessPolicy.cs", "!string.IsNullOrWhiteSpace(userName)", "userName is not null", 1, "Identity.Tests"),
        new("api-quantity", "src/Api/QuoteHandler.cs", "* quantity", "+ quantity", 1, "Api.Tests"),
    ];
}
