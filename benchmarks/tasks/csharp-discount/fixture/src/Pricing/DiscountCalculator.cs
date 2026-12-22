namespace Pricing;

public static class DiscountCalculator
{
    public static decimal FinalPrice(decimal amount)
    {
        var discount = 0m;
        if (amount > 100m)
        {
            discount = 0.10m;
        }

        if (amount > 500m)
        {
            discount = 0.20m;
        }

        return Math.Round(amount * (1 - discount), 2);
    }
}
