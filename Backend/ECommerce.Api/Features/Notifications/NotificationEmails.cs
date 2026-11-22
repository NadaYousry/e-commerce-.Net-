using System.Globalization;
using System.Net;
using ECommerce.Api.Data;
using ECommerce.Api.Domain;
using ECommerce.Api.Entities;
using ECommerce.Api.Infrastructure.Email;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Features.Notifications;

/// <summary>
/// Decides which emails to send for which business events and fills them with data read back from the database.
/// Each method must be called INSIDE the caller's transaction, after its changes were saved: the email is queued in
/// that transaction (see EmailOutboxMessage), so it only exists if the business change is committed.
/// </summary>
public interface INotificationEmails
{
    Task QueueWelcomeAsync(Guid userId);

    /// <summary>When an order becomes Confirmed: right away for cash on delivery, after a successful payment for cards.</summary>
    Task QueueOrderConfirmationAsync(int orderId);

    Task QueueOrderCancellationAsync(int orderId);
}

public sealed class NotificationEmails(
    ECommerceDbContext dbContext,
    EmailTemplateRenderer renderer,
    IOptions<EmailOptions> options,
    TimeProvider timeProvider,
    ILogger<NotificationEmails> logger) : INotificationEmails
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-GB");

    public Task QueueWelcomeAsync(Guid userId) => QueueAsync("Welcome", $"welcome:{userId}", async () =>
    {
        var user = await dbContext.Users.AsNoTracking().SingleAsync(candidate => candidate.Id == userId);
        var email = renderer.Render("WelcomeEmail", $"Welcome to {options.Value.StoreName}", new EmailTemplateModel()
            .Set("CustomerName", user.DisplayName)
            .Set("Email", user.Email));
        return (user.Email!, user.DisplayName, email);
    });

    public Task QueueOrderConfirmationAsync(int orderId) => QueueAsync("OrderConfirmation", $"order-confirmation:{orderId}", async () =>
    {
        var order = await LoadOrderAsync(orderId);
        if (order.OrderStatus != OrderStatus.Confirmed)
        {
            // Never confirm an order that isn't confirmed (e.g. a card order whose payment failed).
            throw new InvalidOperationException($"Order {orderId} is {order.OrderStatus}, not Confirmed.");
        }

        var rows = string.Concat(order.Items.OrderBy(item => item.Id).Select(item => renderer.RenderFragment("OrderItemRow", new EmailTemplateModel()
            .Set("ProductName", item.ProductName)
            .Set("UnitPrice", Money(item.UnitPrice, order.CurrencyCode))
            .Set("Quantity", item.Quantity.ToString(Culture))
            .Set("LineTotal", Money(item.LineTotal, order.CurrencyCode)))));
        var discountRow = order.DiscountTotal > 0
            ? $"<tr><td style=\"padding:4px 0;color:#1f7a4d;\">Discounts</td><td align=\"right\" style=\"padding:4px 0;color:#1f7a4d;\">−{Encode(Money(order.DiscountTotal, order.CurrencyCode))}</td></tr>"
            : string.Empty;
        var addressLines = string.Join("<br>", new[]
        {
            order.StreetAddress,
            order.BuildingApartmentDetails,
            $"{order.City}, {order.Country}",
            order.PhoneNumber,
        }.Where(line => !string.IsNullOrWhiteSpace(line)).Select(Encode));

        var (paymentStatus, paymentDetails) = order.PaymentMethod == PaymentMethod.CashOnDelivery
            ? ("Pay on delivery", $"Please have {Money(order.Total, order.CurrencyCode)} ready for the courier.")
            : ("Payment successful", $"Paid by card ending in {order.Payments.Where(p => p.PaymentStatus == PaymentStatus.Succeeded).Select(p => p.CardLast4).FirstOrDefault()}.");

        var email = renderer.Render("OrderConfirmationEmail", $"Order #{order.Id} confirmed", new EmailTemplateModel()
            .Set("CustomerName", order.FullName)
            .Set("OrderNumber", order.Id.ToString(Culture))
            .Set("OrderDate", Date(order.CreatedAtUtc))
            .SetHtml("ItemRows", rows)
            .Set("Subtotal", Money(order.Subtotal, order.CurrencyCode))
            .SetHtml("DiscountRow", discountRow)
            .Set("Country", order.Country)
            .Set("DeliveryFee", order.DeliveryFee == 0 ? "Free" : Money(order.DeliveryFee, order.CurrencyCode))
            .Set("Total", Money(order.Total, order.CurrencyCode))
            .Set("PaymentStatus", paymentStatus)
            .Set("PaymentDetails", paymentDetails)
            .Set("FullName", order.FullName)
            .SetHtml("AddressLines", addressLines)
            .Set("OrderUrl", OrderUrl(order.Id)),
            preheader: $"We've received order #{order.Id}. Total {Money(order.Total, order.CurrencyCode)}.");
        return (order.User.Email!, order.User.DisplayName, email);
    });

    public Task QueueOrderCancellationAsync(int orderId) => QueueAsync("OrderCancellation", $"order-cancellation:{orderId}", async () =>
    {
        var order = await LoadOrderAsync(orderId);
        if (order.OrderStatus != OrderStatus.Cancelled)
        {
            throw new InvalidOperationException($"Order {orderId} is {order.OrderStatus}, not Cancelled.");
        }

        var cancelledAt = order.StatusHistory.Where(h => h.Status == OrderStatus.Cancelled).Select(h => h.ChangedAtUtc).DefaultIfEmpty(timeProvider.GetUtcNow()).Max();
        var refunded = order.Payments.FirstOrDefault(p => p.PaymentStatus == PaymentStatus.Refunded && p.PaymentMethod == PaymentMethod.MockCard);
        var (headline, details) = refunded is not null
            ? ($"{Money(refunded.Amount, order.CurrencyCode)} refunded", $"The refund goes back to your card ending in {refunded.CardLast4}. It can take 5–10 business days to appear.")
            : order.PaymentMethod == PaymentMethod.CashOnDelivery
                ? ("Nothing to pay", "This order was cash on delivery, so you haven't been charged.")
                : ("No charge", "No payment was taken for this order.");
        var items = order.Items.Sum(item => item.Quantity);

        var email = renderer.Render("OrderCancellationEmail", $"Order #{order.Id} cancelled", new EmailTemplateModel()
            .Set("CustomerName", order.FullName)
            .Set("OrderNumber", order.Id.ToString(Culture))
            .Set("CancelledDate", Date(cancelledAt))
            .Set("ItemSummary", $"{items} {(items == 1 ? "item" : "items")}, {Money(order.Total, order.CurrencyCode)}")
            .Set("RefundHeadline", headline)
            .Set("RefundDetails", details)
            .Set("OrderUrl", OrderUrl(order.Id)));
        return (order.User.Email!, order.User.DisplayName, email);
    });

    /// <summary>
    /// Adds the email to the outbox in the caller's transaction. Building the email can't break the business
    /// operation: if it fails (a template bug, say), the error is logged and the operation carries on without it.
    /// </summary>
    private async Task QueueAsync(string type, string deduplicationKey, Func<Task<(string To, string? Name, RenderedEmail Email)>> build)
    {
        if (dbContext.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Emails must be queued inside the transaction of the change they report.");
        }

        // Already queued for this event (the operation was retried): don't send it twice.
        if (await dbContext.EmailOutbox.AnyAsync(message => message.DeduplicationKey == deduplicationKey))
        {
            return;
        }

        EmailOutboxMessage message;
        try
        {
            var (to, name, email) = await build();
            var now = timeProvider.GetUtcNow();
            message = new EmailOutboxMessage
            {
                Type = type,
                DeduplicationKey = deduplicationKey,
                ToAddress = to,
                ToName = name,
                Subject = email.Subject,
                HtmlBody = email.HtmlBody,
                TextBody = email.TextBody,
                CreatedAtUtc = now,
                NextAttemptAtUtc = now,
            };
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not build the {Type} email ({Key}); it was skipped.", type, deduplicationKey);
            return;
        }

        dbContext.EmailOutbox.Add(message);
        await dbContext.SaveChangesAsync();
    }

    private Task<Order> LoadOrderAsync(int orderId) =>
        dbContext.Orders
            .AsNoTracking()
            .AsSplitQuery()
            .Include(order => order.User)
            .Include(order => order.Items)
            .Include(order => order.Payments)
            .Include(order => order.StatusHistory)
            .SingleAsync(order => order.Id == orderId);

    private string OrderUrl(int orderId) => $"{options.Value.StorefrontUrl.TrimEnd('/')}/orders/{orderId}";

    private static string Money(decimal amount, string currency) => $"{currency} {amount.ToString("N2", Culture)}";

    private static string Date(DateTimeOffset value) => value.UtcDateTime.ToString("d MMMM yyyy, HH:mm 'UTC'", Culture);

    private static string Encode(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
