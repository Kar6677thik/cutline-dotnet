using Catalog;
using Xunit;

namespace CatalogTests;

public sealed class PriceListTests
{
    [Fact]
    public void Mug_has_its_list_price() => Assert.Equal(12.50m, new PriceList().PriceOf("mug"));
}
