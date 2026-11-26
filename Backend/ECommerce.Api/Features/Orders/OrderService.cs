using System.ComponentModel.DataAnnotations;
using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Catalog;
using ECommerce.Api.Features.Notifications;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Features.Orders;

public sealed record OrderItemResponse(
    int ProductId,
    string ProductName,
    string? ImageUrl,
    int Quantity,
    decimal OriginalUnitPrice,
    decimal UnitPrice,
    decimal LineTotal);

public sealed record PaymentAttemptResponse(
    int Id,
    PaymentMethod PaymentMethod,
    PaymentStatus PaymentStatus,
    decimal Amount,
    string? CardLast4,
    string? FailureReason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ProcessedAtUtc);

public sealed record StatusHistoryResponse(OrderStatus Status, DateTimeOffset ChangedAtUtc);

public sealed record OrderCustomerResponse(Guid Id, string DisplayName, string Email);

public sealed record OrderDetailsResponse(
    int Id,
    OrderStatus OrderStatus,
    PaymentStatus PaymentStatus,
    PaymentMethod PaymentMethod,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal DeliveryFee,
    decimal Total,
    string CurrencyCode,
    string FullName,
    string PhoneNumber,
    string Country,
    string City,
    string StreetAddress,
    string? BuildingApartmentDetails,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<OrderItemResponse> Items,
    IReadOnlyList<PaymentAttemptResponse> Payments,
    IReadOnlyList<StatusHistoryResponse> StatusHistory,
    bool CanPay,
    bool CanCancel,
    IReadOnlyList<OrderStatus> NextStatuses,
    OrderCustomerResponse? Customer);

public sealed record OrderSummaryResponse(
    int Id,
    DateTimeOffset CreatedAtUtc,
    OrderStatus OrderStatus,
    PaymentStatus PaymentStatus,
    PaymentMethod PaymentMethod,
    int ItemCount,
    decimal Total,
    string CurrencyCode,
    string FirstItemName,
    string? FirstItemImageUrl,
    OrderCustomerResponse? Customer);

public sealed record UpdateOrderStatusRequest([EnumDataType(typeof(OrderStatus), ErrorMessage = "Choose a valid status.")] OrderStatus Status);

public interface IOrderService
{
    Task<IReadOnlyList<OrderSummaryResponse>> ListForCustomerAsync(Guid userId);
    Task<OrderDetailsResponse> GetForCustomerAsync(Guid userId, int orderId);
    Task<OrderDetailsResponse> CancelByCustomerAsync(Guid userId, int orderId);
    Task<IReadOnlyList<OrderSummaryResponse>> ListForAdminAsync(OrderStatus? status, string? search, int? limit = null);
    Task<OrderDetailsResponse> GetForAdminAsync(int orderId);
    Task<OrderDetailsResponse> UpdateStatusByAdminAsync(Guid adminId, int orderId, OrderStatus newStatus);
}

public sealed class OrderService(
    ECommerceDbContext dbContext,
    IInventoryService inventory,
    INotificationEmails notificationEmails,
    TimeProvider timeProvider) : IOrderService
{
    public Task<IReadOnlyList<OrderSummaryResponse>> ListForCustomerAsync(Guid userId) =>
        ListAsync(dbContext.Orders.Where(order => order.UserId == userId), includeCustomer: false);

    // Filtering by UserId means another customer's order id simply isn't found (404, not 403),
    // so the API doesn't even reveal that the order exists.
    public async Task<OrderDetailsResponse> GetForCustomerAsync(Guid userId, int orderId) =>
        await LoadDetailsAsync(orderId, userId, forAdmin: false) ?? throw new NotFoundException("Order not found.");

    public async Task<OrderDetailsResponse> CancelByCustomerAsync(Guid userId, int orderId)
    {
        var current = await dbContext.Orders
            .Where(order => order.Id == orderId && order.UserId == userId)
            .Select(order => (OrderStatus?)order.OrderStatus)
            .SingleOrDefaultAsync() ?? throw new NotFoundException("Order not found.");

        if (!OrderStatusRules.CustomerCanCancel(current))
        {
            throw new BusinessRuleException($"This order is already {Describe(current)} and can no longer be cancelled.");
        }

        await ChangeStatusAsync(orderId, current, OrderStatus.Cancelled, userId);
        return await GetForCustomerAsync(userId, orderId);
    }

    public Task<IReadOnlyList<OrderSummaryResponse>> ListForAdminAsync(OrderStatus? status, string? search, int? limit = null)
    {
        var orders = dbContext.Orders.AsQueryable();
        if (status is not null)
        {
            orders = orders.Where(order => order.OrderStatus == status);
        }

        var term = TextNormalizer.TrimToNull(search)?.TrimStart('#');
        if (term is not null)
        {
            var pattern = $"%{term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            var orderId = int.TryParse(term, out var parsed) ? parsed : -1;
            orders = orders.Where(order => order.Id == orderId
                || EF.Functions.Like(order.User.DisplayName, pattern, "\\")
                || EF.Functions.Like(order.User.Email!, pattern, "\\")
                || EF.Functions.Like(order.FullName, pattern, "\\"));
        }

        return ListAsync(orders, includeCustomer: true, limit);
    }

    public async Task<OrderDetailsResponse> GetForAdminAsync(int orderId) =>
        await LoadDetailsAsync(orderId, userId: null, forAdmin: true) ?? throw new NotFoundException("Order not found.");

    // Called by any order manager (admin or editor); staffId is recorded in the status history.
    public async Task<OrderDetailsResponse> UpdateStatusByAdminAsync(Guid staffId, int orderId, OrderStatus newStatus)
    {
        var current = await dbContext.Orders
            .Where(order => order.Id == orderId)
            .Select(order => (OrderStatus?)order.OrderStatus)
            .SingleOrDefaultAsync() ?? throw new NotFoundException("Order not found.");

        if (!OrderStatusRules.NextStatusesForAdmin(current).Contains(newStatus))
        {
            throw new BusinessRuleException(current == OrderStatus.Pending && newStatus == OrderStatus.Confirmed
                ? "Pending orders are confirmed automatically when the customer's payment succeeds."
                : $"An order that is {Describe(current)} can't be changed to {Describe(newStatus)}.");
        }

        await ChangeStatusAsync(orderId, current, newStatus, staffId);
        return await GetForAdminAsync(orderId);
    }

    /// <summary>
    /// Moves an order from <paramref name="expected"/> to <paramref name="newStatus"/> in one transaction,
    /// with the side effects of that move (stock returned, payments refunded/settled, history recorded).
    /// </summary>
    private async Task ChangeStatusAsync(int orderId, OrderStatus expected, OrderStatus newStatus, Guid? actorId)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync();

        // Conditional update: only succeeds if nobody changed the order since we read it. It also takes
        // SQLite's write lock, so two simultaneous updates can't both apply.
        var claimed = await dbContext.Orders
            .Where(order => order.Id == orderId && order.OrderStatus == expected)
            .ExecuteUpdateAsync(setters => setters.SetProperty(order => order.OrderStatus, newStatus));
        if (claimed == 0)
        {
            throw new BusinessRuleException("This order was just updated by someone else. Refresh the page and try again.");
        }

        var now = timeProvider.GetUtcNow();
        var payments = await dbContext.Payments.Where(payment => payment.OrderId == orderId).ToListAsync();
        var wasPaid = payments.Any(payment => payment.PaymentStatus == PaymentStatus.Succeeded);

        if (newStatus == OrderStatus.Cancelled)
        {
            // Stock was only taken if the order got as far as Confirmed; a Pending order never held any.
            if (OrderStatusRules.HoldsStock(expected))
            {
                var items = await dbContext.OrderItems.Where(item => item.OrderId == orderId)
                    .Select(item => new { item.ProductId, item.Quantity }).ToListAsync();
                foreach (var item in items)
                {
                    await inventory.ReturnAsync(item.ProductId, item.Quantity);
                }
            }

            foreach (var payment in payments)
            {
                // Mock gateway: a refund is just recorded. A real gateway would be called here.
                if (payment.PaymentStatus == PaymentStatus.Succeeded)
                {
                    payment.PaymentStatus = PaymentStatus.Refunded;
                    payment.ProcessedAtUtc = now;
                }
                else if (payment.PaymentStatus == PaymentStatus.Pending)
                {
                    payment.PaymentStatus = PaymentStatus.Cancelled;
                    payment.ProcessedAtUtc = now;
                }
            }
        }

        if (newStatus == OrderStatus.Delivered)
        {
            // Cash on delivery is collected when the order is delivered.
            foreach (var payment in payments.Where(p => p.PaymentMethod == PaymentMethod.CashOnDelivery && p.PaymentStatus == PaymentStatus.Pending))
            {
                payment.PaymentStatus = PaymentStatus.Succeeded;
                payment.ProcessedAtUtc = now;
            }
        }

        // Keep the order's own payment status in step with its attempts, in the same transaction.
        PaymentStatus? orderPaymentStatus = newStatus switch
        {
            OrderStatus.Cancelled => wasPaid ? PaymentStatus.Refunded : PaymentStatus.Cancelled,
            OrderStatus.Delivered when payments.Any(p => p.PaymentStatus == PaymentStatus.Succeeded) => PaymentStatus.Succeeded,
            _ => null,
        };
        if (orderPaymentStatus is { } paymentStatus)
        {
            await dbContext.Orders
                .Where(order => order.Id == orderId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(order => order.PaymentStatus, paymentStatus));
        }

        dbContext.OrderStatusHistory.Add(new OrderStatusHistory { OrderId = orderId, Status = newStatus, ChangedAtUtc = now, ChangedByUserId = actorId });
        await dbContext.SaveChangesAsync();
        // Built from the data saved just above (e.g. refund recorded), in the same transaction.
        if (newStatus == OrderStatus.Cancelled)
        {
            await notificationEmails.QueueOrderCancellationAsync(orderId);
        }
        else if (newStatus == OrderStatus.OutForDelivery)
        {
            await notificationEmails.QueueOrderOutForDeliveryAsync(orderId);
        }

        await transaction.CommitAsync();
    }

    private async Task<IReadOnlyList<OrderSummaryResponse>> ListAsync(IQueryable<Order> orders, bool includeCustomer, int? limit = null)
    {
        // One projected query: latest payment status, item count, first item and customer per order.
        IQueryable<Order> ordered = orders.AsNoTracking().OrderByDescending(order => order.Id);
        if (limit is not null)
        {
            ordered = ordered.Take(limit.Value);
        }

        var rows = await ordered
            .Select(order => new
            {
                order.Id,
                order.CreatedAtUtc,
                order.OrderStatus,
                order.PaymentMethod,
                order.Total,
                order.CurrencyCode,
                order.PaymentStatus,
                ItemCount = order.Items.Sum(item => item.Quantity),
                FirstItem = order.Items.OrderBy(item => item.Id).Select(item => new
                {
                    item.ProductName,
                    ImageUrl = item.Product.Images.Where(image => image.IsPrimary).Select(image => image.Url).FirstOrDefault(),
                }).FirstOrDefault(),
                Customer = new OrderCustomerResponse(order.User.Id, order.User.DisplayName, order.User.Email ?? string.Empty),
            })
            .ToListAsync();

        return rows.Select(row => new OrderSummaryResponse(
            row.Id,
            row.CreatedAtUtc,
            row.OrderStatus,
            row.PaymentStatus,
            row.PaymentMethod,
            row.ItemCount,
            row.Total,
            row.CurrencyCode,
            row.FirstItem?.ProductName ?? string.Empty,
            row.FirstItem?.ImageUrl,
            includeCustomer ? row.Customer : null)).ToList();
    }

    private async Task<OrderDetailsResponse?> LoadDetailsAsync(int orderId, Guid? userId, bool forAdmin)
    {
        // Split query: one SQL statement per collection instead of one huge joined result.
        var order = await dbContext.Orders
            .AsNoTracking()
            .AsSplitQuery()
            .Include(o => o.Items)
            .Include(o => o.Payments)
            .Include(o => o.StatusHistory)
            .Include(o => o.User)
            .Where(o => o.Id == orderId && (userId == null || o.UserId == userId))
            .SingleOrDefaultAsync();

        if (order is null)
        {
            return null;
        }

        var productIds = order.Items.Select(item => item.ProductId).ToList();
        var images = await dbContext.ProductImages
            .AsNoTracking()
            .Where(image => productIds.Contains(image.ProductId) && image.IsPrimary)
            .ToDictionaryAsync(image => image.ProductId, image => image.Url);

        var payments = order.Payments.OrderBy(payment => payment.Id).ToList();
        var paymentInProgress = payments.Any(payment => payment.PaymentMethod == PaymentMethod.MockCard && payment.PaymentStatus == PaymentStatus.Pending);

        return new OrderDetailsResponse(
            order.Id,
            order.OrderStatus,
            order.PaymentStatus,
            order.PaymentMethod,
            order.Subtotal,
            order.DiscountTotal,
            order.DeliveryFee,
            order.Total,
            order.CurrencyCode,
            order.FullName,
            order.PhoneNumber,
            order.Country,
            order.City,
            order.StreetAddress,
            order.BuildingApartmentDetails,
            order.CreatedAtUtc,
            order.Items.OrderBy(item => item.Id).Select(item => new OrderItemResponse(
                item.ProductId,
                item.ProductName,
                images.GetValueOrDefault(item.ProductId),
                item.Quantity,
                item.OriginalUnitPrice,
                item.UnitPrice,
                item.LineTotal)).ToList(),
            payments.Select(payment => new PaymentAttemptResponse(
                payment.Id,
                payment.PaymentMethod,
                payment.PaymentStatus,
                payment.Amount,
                payment.CardLast4,
                payment.FailureReason,
                payment.CreatedAtUtc,
                payment.ProcessedAtUtc)).ToList(),
            order.StatusHistory.OrderBy(history => history.Id).Select(history => new StatusHistoryResponse(history.Status, history.ChangedAtUtc)).ToList(),
            CanPay: !forAdmin && order.OrderStatus == OrderStatus.Pending && order.PaymentMethod == PaymentMethod.MockCard && !paymentInProgress,
            CanCancel: !forAdmin && OrderStatusRules.CustomerCanCancel(order.OrderStatus),
            NextStatuses: forAdmin ? OrderStatusRules.NextStatusesForAdmin(order.OrderStatus) : [],
            Customer: forAdmin ? new OrderCustomerResponse(order.User.Id, order.User.DisplayName, order.User.Email ?? string.Empty) : null);
    }

    private static string Describe(OrderStatus status) => status switch
    {
        OrderStatus.OutForDelivery => "out for delivery",
        _ => status.ToString().ToLowerInvariant(),
    };
}
