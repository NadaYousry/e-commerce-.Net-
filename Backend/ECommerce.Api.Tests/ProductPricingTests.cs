using System.Globalization;
using ECommerce.Api.Entities;

namespace ECommerce.Api.Tests;

public sealed class ProductPricingTests
{
    [Theory]
    // Values are strings because C# attributes can't hold decimals, and doubles would add rounding noise.
    [InlineData("1000", null, null, "1000")]
    [InlineData("1000", "15", null, "850")]
    [InlineData("99.99", "33", null, "66.99")]   // 66.9933 rounds to 66.99
    [InlineData("10.05", "50", null, "5.03")]    // 5.025 rounds away from zero to 5.03
    [InlineData("1000", null, "250", "750")]
    public void CalculateFinalPrice_AppliesDiscount(string price, string? percent, string? amount, string expected)
    {
        var final = ProductPricing.CalculateFinalPrice(
            decimal.Parse(price, CultureInfo.InvariantCulture),
            percent is null ? null : decimal.Parse(percent, CultureInfo.InvariantCulture),
            amount is null ? null : decimal.Parse(amount, CultureInfo.InvariantCulture));

        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), final);
    }

    [Fact]
    public void Validate_AcceptsValidDiscount()
    {
        Assert.Empty(ProductPricing.Validate(100m, 10m, null));
        Assert.Empty(ProductPricing.Validate(100m, null, 99.99m));
    }

    [Fact]
    public void Validate_RejectsFinalPriceBelowMinimum()
    {
        // 90% off 0.01 leaves 0.001, which rounds to 0.00: below the 0.01 minimum.
        var errors = ProductPricing.Validate(0.01m, 90m, null);

        Assert.True(errors.ContainsKey("DiscountAmount"));
    }
}
