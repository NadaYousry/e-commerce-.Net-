namespace ECommerce.Api.Entities;

public sealed class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public required string ProductName { get; set; }
    /// <summary>The product's regular price when the order was placed.</summary>
    public decimal OriginalUnitPrice { get; set; }
    /// <summary>The price actually paid per unit (after any discount).</summary>
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }
}
