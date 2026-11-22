namespace ECommerce.Api.Entities;

/// <summary>
/// The single place where a product's selling price is calculated.
/// Product listings, the cart quote and checkout all use it, so they can never disagree.
/// </summary>
public static class ProductPricing
{
    public const decimal MinimumPrice = 0.01m;
    public const decimal MaxDiscountPercent = 90m;

    public static decimal CalculateFinalPrice(decimal price, decimal? discountPercent, decimal? discountAmount)
    {
        if (discountPercent is > 0)
        {
            return Math.Round(price * (100m - discountPercent.Value) / 100m, 2, MidpointRounding.AwayFromZero);
        }

        if (discountAmount is > 0)
        {
            return price - discountAmount.Value;
        }

        return price;
    }

    /// <summary>Returns an error message per invalid field, or an empty dictionary when the pricing is valid.</summary>
    public static Dictionary<string, string[]> Validate(decimal price, decimal? discountPercent, decimal? discountAmount)
    {
        var errors = new Dictionary<string, string[]>();

        if (discountPercent is not null && discountAmount is not null)
        {
            errors["DiscountAmount"] = ["Use either a percentage or a fixed amount discount, not both."];
            return errors;
        }

        if (discountPercent is not null && (discountPercent <= 0 || discountPercent > MaxDiscountPercent))
        {
            errors["DiscountPercent"] = [$"Discount percentage must be between 1 and {MaxDiscountPercent:0}."];
        }

        if (discountAmount is not null && (discountAmount <= 0 || discountAmount >= price))
        {
            errors["DiscountAmount"] = ["Discount amount must be greater than 0 and less than the price."];
        }

        if (errors.Count == 0 && CalculateFinalPrice(price, discountPercent, discountAmount) < MinimumPrice)
        {
            errors["DiscountAmount"] = ["The discounted price must be at least 0.01."];
        }

        return errors;
    }
}
