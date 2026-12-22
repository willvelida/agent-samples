using Xunit;

namespace Pricing.Tests;

public class DiscountCalculatorTests
{
    [Fact]
    public void Small_order_has_no_discount() => Assert.Equal(50m, DiscountCalculator.FinalPrice(50m));

    [Fact]
    public void Order_of_exactly_100_gets_ten_percent_off() => Assert.Equal(90m, DiscountCalculator.FinalPrice(100m));
}
