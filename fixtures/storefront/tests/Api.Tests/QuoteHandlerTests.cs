using Api;
using Catalog;
using Xunit;

namespace ApiTests;

public sealed class QuoteHandlerTests
{
    [Fact]
    public void Quote_multiplies_price_by_quantity() =>
        Assert.Equal(25.00m, new QuoteHandler(new PriceList()).Quote("ada", "mug", 2));
}
