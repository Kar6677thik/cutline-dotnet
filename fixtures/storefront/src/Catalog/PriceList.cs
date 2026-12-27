namespace Catalog;

public sealed class PriceList
{
    private readonly Dictionary<string, decimal> _prices = new() { ["mug"] = 12.50m, ["poster"] = 20.00m };

    public decimal PriceOf(string sku) => _prices[sku];
}
