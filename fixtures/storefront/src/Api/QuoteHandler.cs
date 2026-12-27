using Catalog;
using Identity;

namespace Api;

public sealed class QuoteHandler(PriceList prices)
{
    public decimal? Quote(string? userName, string sku, int quantity) =>
        AccessPolicy.CanBuy(userName) ? prices.PriceOf(sku) * quantity : null;
}
