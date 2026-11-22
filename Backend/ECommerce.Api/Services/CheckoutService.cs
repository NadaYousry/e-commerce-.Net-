using System.ComponentModel.DataAnnotations;
using ECommerce.Api.Data;
using ECommerce.Api.Entities;
using ECommerce.Api.Features.Carts;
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
    [Required(ErrorMessage = "Country is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Country must be between 2 and 100 characters.")]
    string Country,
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

// No items, prices or totals in here: the products come from the customer's cart in the database,
// and the server decides what everything costs.
public sealed record CheckoutRequest(
    [Required(ErrorMessage = "Delivery address is required.")]
    CheckoutAddressRequest Address,
    [EnumDataType(typeof(PaymentMethod), ErrorMessage = "Choose a valid payment method.")]
    PaymentMethod PaymentMethod,
    CardDetailsRequest? Card = null);

public sealed record PayOrderRequest([Required(ErrorMessage = "Enter your card details.")] CardDetailsRequest Card);

public interface ICheckoutService
{
    Task<OrderDetailsResponse> PlaceOrderAsync(Guid userId, CheckoutRequest request);
    Task<OrderDetailsResponse> PayAsync(Guid userId, int orderId, CardDetailsRequest card);
}

public sealed class CheckoutService(
    ECommerceDbContext dbContext,
    IOrderPricingService pricingService,
    IPaymentGateway paymentGateway,
    IOrderService orderService,
    ICartService cartService,
    IOptions<PaymentOptions> paymentOptions) : ICheckoutService
{
    public async Task<OrderDetailsResponse> PlaceOrderAsync(Guid userId, CheckoutRequest request)
    {
        string? cardNumber = null;
        if (request.PaymentMethod == PaymentMethod.MockCard)
        {
            cardNumber = ValidateCard(request.Card);
        }

        // What is ordered comes from the customer's cart in the database, never from the request.
        var cartLines = await cartService.GetLinesAsync(userId);
        if (cartLines.Count == 0)
        {
            throw new RequestValidationException("Items", "Your cart is empty.");
        }

        // Prices, discounts, delivery fee and stock all come from the database.
        var quote = await pricingService.QuoteAsync(cartLines);
        if (quote.HasIssues)
        {
            var problems = quote.Lines.Where(line => line.Issue is not null).Select(line => $"{line.ProductName}: {line.IssueMessage}");
            throw new BusinessRuleException($"Some items in your cart can't be ordered. {string.Join(" ", problems)}");
        }

        var now = DateTimeOffset.UtcNow;
        var order = new Order
        {
            UserId = userId,
            CreatedAtUtc = now,
            OrderStatus = OrderStatus.Pending,
            PaymentMethod = request.PaymentMethod,
            CurrencyCode = quote.CurrencyCode,
            Subtotal = quote.Subtotal,
            DiscountTotal = quote.DiscountTotal,
            DeliveryFee = quote.DeliveryFee,
            Total = quote.Total,
            // Strings arrive trimmed by the global JSON converter; the optional line becomes null if blank.
            FullName = request.Address.FullName,
            PhoneNumber = request.Address.PhoneNumber,
            Country = request.Address.Country,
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

        if (request.PaymentMethod == PaymentMethod.CashOnDelivery)
        {
            // Cash on delivery: confirm right away and take the stock, all in one transaction.
            await using var transaction = await dbContext.Database.BeginTransactionAsync();
            foreach (var item in order.Items)
            {
                await ReserveStockAsync(item.ProductId, item.ProductName, item.Quantity);
            }

            order.OrderStatus = OrderStatus.Confirmed;
            order.StatusHistory.Add(new OrderStatusHistory { Status = OrderStatus.Confirmed, ChangedAtUtc = now });
            order.Payments.Add(new Payment
            {
                PaymentMethod = PaymentMethod.CashOnDelivery,
                PaymentStatus = PaymentStatus.Pending,
                Amount = order.Total,
                CurrencyCode = order.CurrencyCode,
                CreatedAtUtc = now,
            });

            dbContext.Orders.Add(order);
            await dbContext.SaveChangesAsync();
            // The cart becomes the order: both changes are saved together or not at all.
            await cartService.ClearUserCartAsync(userId);
            await transaction.CommitAsync();
            return await orderService.GetForCustomerAsync(userId, order.Id);
        }

        // Card: save the order as Pending first (no stock taken) and empty the cart in the same transaction,
        // then try the payment. If the payment fails, the order stays Pending and the customer can retry it.
        await using (var orderTransaction = await dbContext.Database.BeginTransactionAsync())
        {
            dbContext.Orders.Add(order);
            await dbContext.SaveChangesAsync();
            await cartService.ClearUserCartAsync(userId);
            await orderTransaction.CommitAsync();
        }

        return await ChargeAsync(userId, order.Id, cardNumber!, request.Card!);
    }

    public Task<OrderDetailsResponse> PayAsync(Guid userId, int orderId, CardDetailsRequest card)
    {
        var cardNumber = ValidateCard(card);
        return ChargeAsync(userId, orderId, cardNumber, card);
    }

    private async Task<OrderDetailsResponse> ChargeAsync(Guid userId, int orderId, string cardNumber, CardDetailsRequest card)
    {
        var now = DateTimeOffset.UtcNow;
        var transaction = await dbContext.Database.BeginTransactionAsync();
        try
        {
            // 1. Claim the order: this conditional update only matches a Pending order of this customer, and it
            //    takes the database write lock. A second payment request for the same order waits here, then
            //    finds the order already Confirmed and stops: no double charge, no double stock deduction.
            var claimed = await dbContext.Orders
                .Where(order => order.Id == orderId && order.UserId == userId && order.OrderStatus == OrderStatus.Pending)
                .ExecuteUpdateAsync(setters => setters.SetProperty(order => order.OrderStatus, OrderStatus.Pending));
            if (claimed == 0)
            {
                throw await ExplainWhyNotPayableAsync(userId, orderId);
            }

            var order = await dbContext.Orders.Include(o => o.Items).SingleAsync(o => o.Id == orderId);
            if (order.PaymentMethod != PaymentMethod.MockCard)
            {
                throw new BusinessRuleException("This order is paid in cash on delivery.");
            }

            // 2. Re-check the stored totals (computed by the server at checkout) before charging anything.
            if (order.Items.Sum(item => item.LineTotal) + order.DeliveryFee != order.Total)
            {
                throw new InvalidOperationException($"Order {order.Id} totals are inconsistent.");
            }

            // 3. Re-check stock and take it. Throws (and rolls back) if something sold out meanwhile.
            foreach (var item in order.Items)
            {
                await ReserveStockAsync(item.ProductId, item.ProductName, item.Quantity);
            }

            // 4. Charge the amount the server stored, never an amount sent by the browser.
            var result = await paymentGateway.ChargeAsync(new PaymentCharge(order.Total, order.CurrencyCode, cardNumber, card.ExpiryMonth, card.ExpiryYear, card.Cvc));
            var payment = new Payment
            {
                OrderId = order.Id,
                PaymentMethod = PaymentMethod.MockCard,
                Amount = order.Total,
                CurrencyCode = order.CurrencyCode,
                CreatedAtUtc = now,
                ProcessedAtUtc = now,
                CardLast4 = cardNumber[^4..],
                GatewayReference = result.Reference,
            };

            if (result.Succeeded)
            {
                payment.PaymentStatus = PaymentStatus.Succeeded;
                order.OrderStatus = OrderStatus.Confirmed;
                dbContext.Payments.Add(payment);
                dbContext.OrderStatusHistory.Add(new OrderStatusHistory { OrderId = order.Id, Status = OrderStatus.Confirmed, ChangedAtUtc = now });
                await dbContext.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            else
            {
                // 5. Declined: undo the stock reservation, then record the failed attempt on its own.
                //    The order stays Pending so the customer can try another card.
                await transaction.RollbackAsync();
                payment.PaymentStatus = PaymentStatus.Failed;
                payment.FailureReason = result.FailureReason ?? "The payment was declined.";
                dbContext.Payments.Add(payment);
                await dbContext.SaveChangesAsync();
            }
        }
        finally
        {
            await transaction.DisposeAsync();
        }

        return await orderService.GetForCustomerAsync(userId, orderId);
    }

    private async Task<Exception> ExplainWhyNotPayableAsync(Guid userId, int orderId)
    {
        var status = await dbContext.Orders
            .Where(order => order.Id == orderId && order.UserId == userId)
            .Select(order => (OrderStatus?)order.OrderStatus)
            .SingleOrDefaultAsync();

        return status switch
        {
            null => new NotFoundException("Order not found."),
            OrderStatus.Cancelled => new BusinessRuleException("This order was cancelled, so it can't be paid."),
            _ => new BusinessRuleException("This order has already been paid."),
        };
    }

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

        return CardValidator.Validate(card, DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Decrements stock with one conditional UPDATE ("... WHERE StockQuantity >= quantity").
    /// If another order took the stock in the meantime, no row matches and the operation fails,
    /// instead of the stock going negative.
    /// </summary>
    private async Task ReserveStockAsync(int productId, string productName, int quantity)
    {
        var updated = await dbContext.Products
            .Where(product => product.Id == productId && product.IsActive && product.StockQuantity >= quantity)
            .ExecuteUpdateAsync(setters => setters.SetProperty(product => product.StockQuantity, product => product.StockQuantity - quantity));

        if (updated == 0)
        {
            throw new BusinessRuleException($"'{productName}' no longer has enough stock.");
        }
    }
}
