namespace ECommerce.Api.Entities;

/// <summary>Every status an order has been in, with when it happened. Drives the customer's delivery tracker.</summary>
public sealed class OrderStatusHistory
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public OrderStatus Status { get; set; }
    public DateTimeOffset ChangedAtUtc { get; set; }
    /// <summary>Who made the change (null when the system did it, e.g. after a successful payment).</summary>
    public Guid? ChangedByUserId { get; set; }
}

/// <summary>The order lifecycle as data: which status may follow which, and who may cancel.</summary>
public static class OrderStatusRules
{
    /// <summary>The normal delivery path, in order (used for the tracker).</summary>
    public static readonly IReadOnlyList<OrderStatus> DeliveryPath =
        [OrderStatus.Pending, OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Shipped, OrderStatus.OutForDelivery, OrderStatus.Delivered];

    // Pending -> Confirmed is not here: only a successful payment (or placing a cash-on-delivery order) confirms an order.
    private static readonly Dictionary<OrderStatus, OrderStatus[]> AdminTransitions = new()
    {
        [OrderStatus.Pending] = [OrderStatus.Cancelled],
        [OrderStatus.Confirmed] = [OrderStatus.Preparing, OrderStatus.Cancelled],
        [OrderStatus.Preparing] = [OrderStatus.Shipped, OrderStatus.Cancelled],
        [OrderStatus.Shipped] = [OrderStatus.OutForDelivery],
        [OrderStatus.OutForDelivery] = [OrderStatus.Delivered],
        [OrderStatus.Delivered] = [],
        [OrderStatus.Cancelled] = [],
    };

    public static IReadOnlyList<OrderStatus> NextStatusesForAdmin(OrderStatus current) => AdminTransitions[current];

    public static bool CustomerCanCancel(OrderStatus current) =>
        current is OrderStatus.Pending or OrderStatus.Confirmed;

    /// <summary>Stock is taken when an order becomes Confirmed and must be returned if it is cancelled afterwards.</summary>
    public static bool HoldsStock(OrderStatus status) =>
        status is OrderStatus.Confirmed or OrderStatus.Preparing or OrderStatus.Shipped or OrderStatus.OutForDelivery or OrderStatus.Delivered;
}
