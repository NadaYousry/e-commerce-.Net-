namespace ECommerce.Api.Entities;

public sealed class Product
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Description { get; set; }
    public string CurrencyCode { get; set; } = "EGP";
    public int StockQuantity { get; set; }
    public bool IsActive { get; set; } = true;

    public int CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    // The price fields can only be changed together through SetPricing, so FinalPrice never drifts from them.
    public decimal Price { get; private set; }
    public decimal? DiscountPercent { get; private set; }
    public decimal? DiscountAmount { get; private set; }

    /// <summary>The selling price after the discount. Stored so the API can filter and sort by it in SQL.</summary>
    public decimal FinalPrice { get; private set; }

    public ICollection<ProductImage> Images { get; } = new List<ProductImage>();
    public ICollection<OrderItem> OrderItems { get; } = new List<OrderItem>();

    public void SetPricing(decimal price, decimal? discountPercent = null, decimal? discountAmount = null)
    {
        Price = price;
        DiscountPercent = discountPercent;
        DiscountAmount = discountAmount;
        FinalPrice = ProductPricing.CalculateFinalPrice(price, discountPercent, discountAmount);
    }
}
