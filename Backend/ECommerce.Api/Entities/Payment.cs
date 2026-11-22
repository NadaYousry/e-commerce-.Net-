namespace ECommerce.Api.Entities;

public enum PaymentMethod
{
    CashOnDelivery,
    MockCard
}

public enum PaymentStatus
{
    Pending,
    Succeeded,
    Failed,
    Refunded,
    Cancelled
}

/// <summary>One payment attempt for an order. Card details are never stored, only the last 4 digits.</summary>
public sealed class Payment
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public PaymentMethod PaymentMethod { get; set; }
    public PaymentStatus PaymentStatus { get; set; }
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "EGP";
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? ProcessedAtUtc { get; set; }
    public string? CardLast4 { get; set; }
    /// <summary>Why the gateway declined the payment, shown to the customer.</summary>
    public string? FailureReason { get; set; }
    public string? GatewayReference { get; set; }
}
