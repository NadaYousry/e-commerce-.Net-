namespace ECommerce.Api.Entities;

/// <summary>
/// Stored as text, so the original "Confirmed"/"Cancelled" rows stay valid after new values were added.
/// Allowed transitions are defined in OrderStatusRules.
/// </summary>
public enum OrderStatus
{
    Pending,
    Confirmed,
    Preparing,
    Shipped,
    OutForDelivery,
    Delivered,
    Cancelled,
}

public sealed class Order
{
    public int Id { get; set; }
    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public OrderStatus OrderStatus { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public string CurrencyCode { get; set; } = "EGP";

    // All amounts are calculated by the backend when the order is placed and stored, so the order keeps
    // the prices the customer agreed to even if product prices or delivery rules change later.
    /// <summary>Sum of original (pre-discount) prices.</summary>
    public decimal Subtotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal DeliveryFee { get; set; }
    /// <summary>Subtotal - DiscountTotal + DeliveryFee: the amount charged.</summary>
    public decimal Total { get; set; }

    public required string FullName { get; set; }
    public required string PhoneNumber { get; set; }
    public required string Country { get; set; }
    public required string City { get; set; }
    public required string StreetAddress { get; set; }
    public string? BuildingApartmentDetails { get; set; }

    public ICollection<OrderItem> Items { get; } = new List<OrderItem>();
    /// <summary>One row per payment attempt (a failed card payment can be retried).</summary>
    public ICollection<Payment> Payments { get; } = new List<Payment>();
    public ICollection<OrderStatusHistory> StatusHistory { get; } = new List<OrderStatusHistory>();
}
