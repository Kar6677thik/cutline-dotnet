using Checkout;
using Xunit;

namespace CheckoutTests;

public sealed class CheckoutCalculatorTests
{
    [Fact]
    public void Hundred_dollar_cart_with_ten_dollar_coupon_ships_free() =>
        Assert.Equal(0.00m, CheckoutCalculator.Price(100.00m, coupon: 10.00m, express: false).Shipping);

    [Fact]
    public void Small_cart_pays_standard_shipping() =>
        Assert.Equal(5.00m, CheckoutCalculator.Price(20.00m, coupon: 0.00m, express: false).Shipping);

    [Fact]
    public void Total_adds_up()
    {
        Quote quote = CheckoutCalculator.Price(100.00m, coupon: 30.00m, express: true);

        Assert.Equal(quote.Subtotal - quote.Discount + quote.Shipping + quote.Tax, quote.Total);
    }
}
