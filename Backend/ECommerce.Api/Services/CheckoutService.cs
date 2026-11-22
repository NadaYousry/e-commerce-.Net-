using System.ComponentModel.DataAnnotations;
using ECommerce.Api.Data;
using ECommerce.Api.Entities;
using ECommerce.Api.Features.Carts;
using ECommerce.Api.Features.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Services;

public sealed record CheckoutAddressRequest(
    [Required(ErrorMessage = "Full name is required.")]
    [StringLength(100, MinimumLength = 3, ErrorMessage = "Full name must be between 3 and 100 characters.")]
    string FullName,
    [Required(ErrorMessage = "Phone number is required.")]
    [RegularExpression(ValidationRules.PhonePattern, ErrorMessage = "Enter a valid phone number (7–20 digits, optional leading +).")]
    string PhoneNumber,
    // An ISO code chosen from GET /api/delivery/countries. The server looks up the country name and fee itself.
    [Required(ErrorMessage = "Choose a delivery country.")]
    [StringLength(2, MinimumLength = 2, ErrorMessage = "Choose a delivery country.")]
    string CountryCode,
    [Required(ErrorMessage = "City is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "City must be between 2 and 100 characters.")]
    string City,
    [Required(ErrorMessage = "Street address is required.")]
    [StringLength(200, MinimumLength = 3, ErrorMessage = "Street address must be between 3 and 200 characters.")]
    string StreetAddress,
    [StringLength(100, ErrorMessage = "Building / apartment must be 100 characters or fewer.")]
    string? BuildingApartmentDetails);

public sealed record CheckoutLineRequest(
    [Range(1, int.MaxValue, ErrorMessage = "Product id is invalid.")]
    int ProductId,
    [Range(1, 1000, ErrorMessage = "Quantity must be between 1 and 1000.")]
    int Quantity);

// No items, prices, totals or statuses in here: the products come from the customer's cart in the database,
// the server decides what everything costs, and only the server sets payment statuses.
public sealed record CheckoutRequest(
    [Required(ErrorMessage = "Delivery address is required.")]
    CheckoutAddressRequest Address,
    [EnumDataType(typeof(PaymentMethod), ErrorMessage = "Choose a valid payment method.")]
    PaymentMethod PaymentMethod,
    CardDetailsRequest? Card = null,
    // Created by the checkout page when it opens (a UUID). Sending the same id again returns the same order.
    [Required(ErrorMessage = "Checkout id is required. Please reload the checkout page.")]
    Guid? CheckoutId = null);

public sealed record PayOrderRequest([Required(ErrorMessage = "Enter your card details.")] CardDetailsRequest Card);

/// <summary>What the customer would pay for their cart if delivered to the chosen country. All computed by the server.</summary>
/// <param name="Total">Subtotal - DiscountTotal + DeliveryFee.</param>
public sealed record CheckoutSummaryResponse(
    IReadOnlyList<QuoteLine> Lines,
    int ItemCount,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal DeliveryFee,
    decimal Total,
    string CurrencyCode,
    bool HasIssues,
    DeliveryQuote Delivery);

public interface ICheckoutService
{
    /// <summary>Prices the customer's cart with delivery to <paramref name="countryCode"/> (shown at checkout before ordering).</summary>
    Task<CheckoutSummaryResponse> GetSummaryAsync(Guid userId, string countryCode);
    Task<OrderDetailsResponse> PlaceOrderAsync(Guid userId, CheckoutRequest request);
    Task<OrderDetailsResponse> PayAsync(Guid userId, int orderId, CardDetailsRequest card);
}

/// <summary>
/// Turns the customer's cart into an order and takes card payments for it.
///
/// Card payment flow (each numbered step is its own short database transaction):
///   1. StartAttemptAsync: check the order can be paid and the stock is there; save a Pending attempt.
///      A unique index allows one Pending attempt per order, so a second "Pay" click is refused.
///   2. Call the gateway, outside any transaction. A real gateway call can take seconds; holding SQLite's
///      single write lock that long would freeze every other write in the shop.
///   3. CompleteAttemptAsync: record the result. Only on success is the stock taken and the order confirmed.
///      A failed payment never touches stock or the order status.
/// </summary>
public sealed class CheckoutService(
    ECommerceDbContext dbContext,
    IOrderPricingService pricingService,
    IPaymentGateway paymentGateway,
    IOrderService orderService,
    ICartService cartService,
    IDeliveryFeeCalculator deliveryFeeCalculator,
    INotificationEmails notificationEmails,
    IOptions<PaymentOptions> paymentOptions,
    TimeProvider timeProvider,
    ILogger<CheckoutService> logger) : ICheckoutService
{
    private const string UnsupportedCountryMessage = "We don't deliver to this country. Please choose another one.";

    private sealed record StartedAttempt(int PaymentId, decimal Amount, string CurrencyCode);

    public async Task<CheckoutSummaryResponse> GetSummaryAsync(Guid userId, string countryCode)
    {
        var lines = await cartService.GetLinesAsync(userId);
        var quote = await pricingService.QuoteAsync(lines);
        var delivery = await deliveryFeeCalculator.CalculateAsync(countryCode, quote.Total)
            ?? throw new RequestValidationException("CountryCode", UnsupportedCountryMessage);

        return new CheckoutSummaryResponse(
            quote.Lines,
            lines.Sum(line => line.Quantity),
            quote.Subtotal,
            quote.DiscountTotal,
            delivery.Fee,
            quote.Total + delivery.Fee,
            quote.CurrencyCode,
            quote.HasIssues,
            delivery);
    }

    public async Task<OrderDetailsResponse> PlaceOrderAsync(Guid userId, CheckoutRequest request)
    {
        var checkoutId = request.CheckoutId
            ?? throw new RequestValidationException(nameof(CheckoutRequest.CheckoutId), "Checkout id is required. Please reload the checkout page.");

        // Same checkout submitted again (double click, network retry): answer with the order it already created.
        if (await FindOrderIdAsync(userId, checkoutId) is { } existingId)
        {
            return await orderService.GetForCustomerAsync(userId, existingId);
        }

        string? cardNumber = null;
        if (request.PaymentMethod == PaymentMethod.MockCard)
        {
            cardNumber = ValidateCard(request.Card);
        }

        int orderId;
        await using (var transaction = await dbContext.Database.BeginTransactionAsync())
        {
            // Checked again inside the transaction. On SQLite the transaction holds the write lock, so a duplicate
            // request that arrived at the same moment waits here and then finds the first order.
            if (await FindOrderIdAsync(userId, checkoutId) is { } raceId)
            {
                return await orderService.GetForCustomerAsync(userId, raceId);
            }

            // What is ordered comes from the customer's cart in the database, never from the request.
            var cartLines = await cartService.GetLinesAsync(userId);
            if (cartLines.Count == 0)
            {
                throw new RequestValidationException("Items", "Your cart is empty.");
            }

            // Prices, discounts, delivery fee and stock all come from the database. Checked before the order
            // exists, so a problem here never leaves a half-made order behind.
            var quote = await pricingService.QuoteAsync(cartLines);
            if (quote.HasIssues)
            {
                var problems = quote.Lines.Where(line => line.Issue is not null).Select(line => $"{line.ProductName}: {line.IssueMessage}");
                throw new BusinessRuleException($"Some items in your cart can't be ordered. {string.Join(" ", problems)}");
            }

            // The fee is looked up from the country the customer chose; a fee or total sent by the browser
            // would simply be ignored (the request has no such fields). No delivery fee, no order.
            var delivery = await deliveryFeeCalculator.CalculateAsync(request.Address.CountryCode, quote.Total)
                ?? throw new RequestValidationException("Address.CountryCode", UnsupportedCountryMessage);

            var order = BuildOrder(userId, checkoutId, request, quote, delivery);

            if (request.PaymentMethod == PaymentMethod.CashOnDelivery)
            {
                // Cash on delivery: confirmed right away and the stock is taken now. Paid when delivered.
                foreach (var item in order.Items)
                {
                    if (!await TryTakeStockAsync(item.ProductId, item.Quantity))
                    {
                        throw new BusinessRuleException($"'{item.ProductName}' no longer has enough stock.");
                    }
                }

                order.OrderStatus = OrderStatus.Confirmed;
                order.StatusHistory.Add(new OrderStatusHistory { Status = OrderStatus.Confirmed, ChangedAtUtc = order.CreatedAtUtc });
                order.Payments.Add(new Payment
                {
                    PaymentMethod = PaymentMethod.CashOnDelivery,
                    PaymentStatus = PaymentStatus.Pending,
                    Amount = order.Total,
                    CurrencyCode = order.CurrencyCode,
                    CreatedAtUtc = order.CreatedAtUtc,
                });
            }

            dbContext.Orders.Add(order);
            await dbContext.SaveChangesAsync();
            // The cart becomes the order: both changes are saved together or not at all.
            await cartService.ClearUserCartAsync(userId);
            if (order.OrderStatus == OrderStatus.Confirmed)
            {
                // Cash on delivery is confirmed now. (Card orders are confirmed - and emailed - only after payment.)
                await notificationEmails.QueueOrderConfirmationAsync(order.Id);
            }

            await transaction.CommitAsync();
            orderId = order.Id;
        }

        // From here on the order exists, so every outcome (paid, declined...) is returned as the order itself.
        // The customer always learns the order number and can retry a failed payment from it.
        return request.PaymentMethod == PaymentMethod.MockCard
            ? await ChargeAsync(userId, orderId, cardNumber!, request.Card!)
            : await orderService.GetForCustomerAsync(userId, orderId);
    }

    public Task<OrderDetailsResponse> PayAsync(Guid userId, int orderId, CardDetailsRequest card)
    {
        var cardNumber = ValidateCard(card);
        return ChargeAsync(userId, orderId, cardNumber, card);
    }

    private async Task<OrderDetailsResponse> ChargeAsync(Guid userId, int orderId, string cardNumber, CardDetailsRequest card)
    {
        dbContext.ChangeTracker.Clear();
        var attempt = await StartAttemptAsync(userId, orderId, cardNumber);
        if (attempt is not null)
        {
            PaymentGatewayResult result;
            try
            {
                // The amount is the one the server stored at checkout, never an amount sent by the browser.
                result = await paymentGateway.ChargeAsync(new PaymentCharge(
                    attempt.Amount, attempt.CurrencyCode, cardNumber, card.ExpiryMonth, card.ExpiryYear, card.Cvc,
                    IdempotencyKey: $"payment-{attempt.PaymentId}"));
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Payment gateway call failed for payment {PaymentId}.", attempt.PaymentId);
                result = new PaymentGatewayResult(false, "We couldn't reach the payment provider. Please try again.", null);
            }

            await CompleteAttemptAsync(orderId, attempt.PaymentId, result);
        }

        return await orderService.GetForCustomerAsync(userId, orderId);
    }

    /// <summary>Step 1. Returns null when the attempt was refused before charging (it is then saved as Failed).</summary>
    private async Task<StartedAttempt?> StartAttemptAsync(Guid userId, int orderId, string cardNumber)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync();
        var order = await dbContext.Orders
            .Include(o => o.Items)
            .Include(o => o.Payments)
            .SingleOrDefaultAsync(o => o.Id == orderId && o.UserId == userId)
            ?? throw new NotFoundException("Order not found.");

        if (order.PaymentMethod != PaymentMethod.MockCard)
        {
            throw new BusinessRuleException("This order is paid in cash on delivery.");
        }

        if (order.OrderStatus == OrderStatus.Cancelled)
        {
            throw new BusinessRuleException("This order was cancelled, so it can't be paid.");
        }

        if (order.OrderStatus != OrderStatus.Pending || order.PaymentStatus == PaymentStatus.Succeeded)
        {
            throw new BusinessRuleException("This order has already been paid.");
        }

        var now = timeProvider.GetUtcNow();
        var timeout = TimeSpan.FromMinutes(paymentOptions.Value.PendingAttemptTimeoutMinutes);
        foreach (var inFlight in order.Payments.Where(payment => payment.PaymentStatus == PaymentStatus.Pending))
        {
            if (now - inFlight.CreatedAtUtc < timeout)
            {
                throw new BusinessRuleException("A payment for this order is already being processed. Please wait a moment.");
            }

            // The server stopped in the middle of this attempt. With the mock nothing was charged; a real
            // integration would ask the gateway for the attempt's status here (using its idempotency key).
            inFlight.PaymentStatus = PaymentStatus.Failed;
            inFlight.FailureReason = "This payment attempt timed out. You were not charged.";
            inFlight.ProcessedAtUtc = now;
        }

        // Re-check the stored totals (computed by the server at checkout) before charging anything.
        if (order.Items.Sum(item => item.LineTotal) + order.DeliveryFee != order.Total)
        {
            throw new InvalidOperationException($"Order {order.Id} totals are inconsistent.");
        }

        var payment = new Payment
        {
            PaymentMethod = PaymentMethod.MockCard,
            PaymentStatus = PaymentStatus.Pending,
            Amount = order.Total,
            CurrencyCode = order.CurrencyCode,
            CreatedAtUtc = now,
            CardLast4 = cardNumber[^4..],
        };
        order.Payments.Add(payment);

        // Don't charge for something we can't ship. Stock is only checked here; it is taken after the charge.
        var shortage = await FindStockShortageAsync(order.Items);
        if (shortage is not null)
        {
            Fail(order, payment, $"“{shortage}” no longer has enough stock, so your card wasn't charged.", now);
        }

        try
        {
            await dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // The "one Pending attempt per order" index fired: another request started paying this order.
            throw new BusinessRuleException("A payment for this order is already being processed. Please wait a moment.");
        }

        await transaction.CommitAsync();
        return shortage is null ? new StartedAttempt(payment.Id, payment.Amount, payment.CurrencyCode) : null;
    }

    /// <summary>Step 3. Records the gateway's answer. Stock is taken (exactly once) only for a successful charge.</summary>
    private async Task CompleteAttemptAsync(int orderId, int paymentId, PaymentGatewayResult result)
    {
        dbContext.ChangeTracker.Clear();
        var now = timeProvider.GetUtcNow();
        var order = await dbContext.Orders.Include(o => o.Items).SingleAsync(o => o.Id == orderId);
        var payment = await dbContext.Payments.SingleAsync(p => p.Id == paymentId);
        payment.GatewayReference = result.Reference;

        if (!result.Succeeded)
        {
            // Declined: nothing else changes. The order stays Pending (not paid, no stock taken) and can be retried.
            Fail(order, payment, result.FailureReason ?? "The payment was declined.", now);
            await dbContext.SaveChangesAsync();
            return;
        }

        if (order.OrderStatus != OrderStatus.Pending)
        {
            // The customer cancelled the order while the payment was being processed.
            await RefundAsync(order, payment, "The order was cancelled while the payment was processed, so the charge was refunded.", now);
            return;
        }

        await using (var transaction = await dbContext.Database.BeginTransactionAsync())
        {
            string? soldOut = null;
            foreach (var item in order.Items)
            {
                if (!await TryTakeStockAsync(item.ProductId, item.Quantity))
                {
                    soldOut = item.ProductName;
                    break;
                }
            }

            if (soldOut is null)
            {
                payment.PaymentStatus = PaymentStatus.Succeeded;
                payment.ProcessedAtUtc = now;
                order.PaymentStatus = PaymentStatus.Succeeded;
                order.OrderStatus = OrderStatus.Confirmed;
                dbContext.OrderStatusHistory.Add(new OrderStatusHistory { OrderId = order.Id, Status = OrderStatus.Confirmed, ChangedAtUtc = now });
                await dbContext.SaveChangesAsync();
                // Only a successful payment ever reaches this line, so a failed one never sends a confirmation.
                await notificationEmails.QueueOrderConfirmationAsync(order.Id);
                await transaction.CommitAsync();
                return;
            }

            // Undo any stock taken for the earlier items of this order.
            await transaction.RollbackAsync();
            await RefundAsync(order, payment, $"“{soldOut}” sold out while your payment was processed, so the charge was refunded.", now);
        }
    }

    // Mock gateway: a refund is just recorded. A real gateway's refund call would go here.
    private async Task RefundAsync(Order order, Payment payment, string reason, DateTimeOffset now)
    {
        payment.PaymentStatus = PaymentStatus.Refunded;
        payment.FailureReason = reason;
        payment.ProcessedAtUtc = now;
        if (order.OrderStatus == OrderStatus.Pending)
        {
            order.PaymentStatus = PaymentStatus.Failed;
        }

        await dbContext.SaveChangesAsync();
    }

    private static void Fail(Order order, Payment payment, string reason, DateTimeOffset now)
    {
        payment.PaymentStatus = PaymentStatus.Failed;
        payment.FailureReason = reason;
        payment.ProcessedAtUtc = now;
        order.PaymentStatus = PaymentStatus.Failed;
    }

    private Order BuildOrder(Guid userId, Guid checkoutId, CheckoutRequest request, CartQuoteResponse quote, DeliveryQuote delivery)
    {
        var now = timeProvider.GetUtcNow();
        var order = new Order
        {
            UserId = userId,
            CheckoutId = checkoutId,
            CreatedAtUtc = now,
            OrderStatus = OrderStatus.Pending,
            PaymentStatus = PaymentStatus.Pending,
            PaymentMethod = request.PaymentMethod,
            CurrencyCode = quote.CurrencyCode,
            // Snapshots: the order keeps what was charged even if prices or delivery fees change later.
            Subtotal = quote.Subtotal,
            DiscountTotal = quote.DiscountTotal,
            DeliveryFee = delivery.Fee,
            Total = quote.Total + delivery.Fee,
            // Strings arrive trimmed by the global JSON converter; the optional line becomes null if blank.
            FullName = request.Address.FullName,
            PhoneNumber = request.Address.PhoneNumber,
            Country = delivery.CountryName,
            CountryCode = delivery.CountryCode,
            City = request.Address.City,
            StreetAddress = request.Address.StreetAddress,
            BuildingApartmentDetails = TextNormalizer.TrimToNull(request.Address.BuildingApartmentDetails),
        };

        foreach (var line in quote.Lines)
        {
            order.Items.Add(new OrderItem
            {
                ProductId = line.ProductId,
                ProductName = line.ProductName,
                OriginalUnitPrice = line.UnitPrice,
                UnitPrice = line.FinalUnitPrice,
                Quantity = line.Quantity,
                LineTotal = line.LineTotal,
            });
        }

        order.StatusHistory.Add(new OrderStatusHistory { Status = OrderStatus.Pending, ChangedAtUtc = now });
        return order;
    }

    private Task<int?> FindOrderIdAsync(Guid userId, Guid checkoutId) =>
        dbContext.Orders
            .Where(order => order.UserId == userId && order.CheckoutId == checkoutId)
            .Select(order => (int?)order.Id)
            .SingleOrDefaultAsync();

    private string ValidateCard(CardDetailsRequest? card)
    {
        if (!paymentOptions.Value.MockGatewayEnabled)
        {
            throw new RequestValidationException(nameof(CheckoutRequest.PaymentMethod), "Card payments aren't available right now. Please choose cash on delivery.");
        }

        if (card is null)
        {
            throw new RequestValidationException(nameof(CheckoutRequest.Card), "Enter your card details.");
        }

        return CardValidator.Validate(card, timeProvider.GetUtcNow());
    }

    /// <summary>The name of the first product without enough stock (or no longer sold), or null if all are available.</summary>
    private async Task<string?> FindStockShortageAsync(IEnumerable<OrderItem> items)
    {
        foreach (var item in items)
        {
            var available = await dbContext.Products
                .AnyAsync(product => product.Id == item.ProductId && product.IsActive && product.StockQuantity >= item.Quantity);
            if (!available)
            {
                return item.ProductName;
            }
        }

        return null;
    }

    /// <summary>
    /// Decrements stock with one conditional UPDATE ("... WHERE StockQuantity >= quantity").
    /// If another order took the stock in the meantime, no row matches and this returns false,
    /// instead of the stock going negative.
    /// </summary>
    private async Task<bool> TryTakeStockAsync(int productId, int quantity) =>
        await dbContext.Products
            .Where(product => product.Id == productId && product.IsActive && product.StockQuantity >= quantity)
            .ExecuteUpdateAsync(setters => setters.SetProperty(product => product.StockQuantity, product => product.StockQuantity - quantity)) == 1;
}
