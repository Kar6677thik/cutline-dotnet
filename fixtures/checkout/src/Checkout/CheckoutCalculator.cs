namespace Checkout;

public sealed record Quote(decimal Subtotal, decimal Discount, decimal Shipping, decimal Tax, string Currency)
{
    public decimal Total => Subtotal - Discount + Shipping + Tax;
}

public static class CheckoutCalculator
{
    public static Quote Price(decimal subtotal, decimal coupon, bool express)
    {
        decimal discount = Math.Min(coupon, Rates.CouponCap);
        decimal tax = decimal.Round((subtotal - discount) * Rates.Tax, 2);
        return new Quote(subtotal, discount, Shipping(subtotal, discount, express), tax, Rates.CurrencyLabel);
    }

    private static decimal Shipping(decimal subtotal, decimal discount, bool express)
    {
        if (express)
        {
            return Rates.ExpressShipping;
        }

        decimal eligible = subtotal;
        return eligible >= Rates.FreeShippingThreshold ? 0.00m : Rates.StandardShipping;
    }
}
