using System.ComponentModel.DataAnnotations;
using ECommerce.Api.Data;
using ECommerce.Api.Entities;
using Microsoft.EntityFrameworkCore;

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

public sealed record CheckoutRequest(
    [Required(ErrorMessage = "Your cart is empty.")]
    [MinLength(1, ErrorMessage = "Your cart is empty.")]
    IReadOnlyCollection<CheckoutLineRequest> Items,
    [Required(ErrorMessage = "Delivery address is required.")]
    CheckoutAddressRequest Address,
    [EnumDataType(typeof(PaymentMethod), ErrorMessage = "Choose a valid payment method.")]
    PaymentMethod PaymentMethod,
    bool? MockCardSucceeded = null);

public sealed record OrderItemSummary(
    int ProductId,
    string ProductName,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal);

public sealed record CheckoutResult(
    int OrderId,
    OrderStatus OrderStatus,
    PaymentStatus PaymentStatus,
    decimal Subtotal,
    string CurrencyCode,
    string FullName,
    string PhoneNumber,
    string Country,
    string City,
    string StreetAddress,
    string? BuildingApartmentDetails,
    PaymentMethod PaymentMethod,
    IReadOnlyCollection<OrderItemSummary> Items);

public sealed record OrderDetailsResponse(
    int Id,
    string OrderStatus,
    string PaymentStatus,
    decimal Subtotal,
    string CurrencyCode,
    string FullName,
    string PhoneNumber,
    string Country,
    string City,
    string StreetAddress,
    string? BuildingApartmentDetails,
    string PaymentMethod,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyCollection<OrderItemSummary> Items);

public interface ICheckoutService
{
    Task<CheckoutResult> CheckoutAsync(Guid userId, CheckoutRequest request);
    Task<OrderDetailsResponse?> GetOrderForUserAsync(Guid userId, int orderId);
    Task<IReadOnlyCollection<OrderDetailsResponse>> GetOrdersForUserAsync(Guid userId);
}

public sealed class CheckoutService(ECommerceDbContext dbContext, IOrderPricingService pricingService) : ICheckoutService
{
    public async Task<CheckoutResult> CheckoutAsync(Guid userId, CheckoutRequest request)
    {
        if (request.Items is null || request.Items.Count == 0)
        {
            throw new RequestValidationException("Items", "Your cart is empty.");
        }

        if (request.Items.Any(item => item.Quantity <= 0))
        {
            throw new RequestValidationException("Items", "Product quantities must be positive.");
        }

        if (request.Items.Select(item => item.ProductId).Distinct().Count() != request.Items.Count)
        {
            throw new RequestValidationException("Items", "Each product can only appear once in a checkout request.");
        }

        if (request.PaymentMethod == PaymentMethod.MockCard && request.MockCardSucceeded is null)
        {
            throw new RequestValidationException(nameof(CheckoutRequest.MockCardSucceeded), "Choose whether the mock card payment succeeds.");
        }

        // Prices and stock come from the database; nothing the browser sent about prices is used.
        var quote = await pricingService.QuoteAsync(request.Items);
        if (quote.HasIssues)
        {
            var problems = quote.Lines
                .Where(line => line.Issue is not null)
                .Select(line => $"{line.ProductName}: {line.IssueMessage}");
            throw new BusinessRuleException($"Some items in your cart can't be ordered. {string.Join(" ", problems)}");
        }

        var subtotal = quote.Total;
        var orderStatus = request.PaymentMethod == PaymentMethod.MockCard
            ? (request.MockCardSucceeded == true ? OrderStatus.Confirmed : OrderStatus.Cancelled)
            : OrderStatus.Confirmed;

        var paymentStatus = request.PaymentMethod switch
        {
            PaymentMethod.CashOnDelivery => PaymentStatus.Pending,
            PaymentMethod.MockCard when request.MockCardSucceeded == true => PaymentStatus.Succeeded,
            PaymentMethod.MockCard => PaymentStatus.Failed,
            _ => throw new InvalidOperationException("Unsupported payment method.")
        };

        var order = new Order
        {
            UserId = userId,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            OrderStatus = orderStatus,
            CurrencyCode = "EGP",
            Subtotal = subtotal,
            // String fields arrive already trimmed by the global JSON converter.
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
                UnitPrice = line.FinalUnitPrice,
                Quantity = line.Quantity,
                LineTotal = line.LineTotal,
            });
        }

        // Stock update and order insert succeed or fail together.
        await using var transaction = await dbContext.Database.BeginTransactionAsync();

        if (orderStatus == OrderStatus.Confirmed)
        {
            foreach (var line in quote.Lines)
            {
                await ReserveStockAsync(line.ProductId, line.ProductName, line.Quantity);
            }
        }

        order.Payment = new Payment
        {
            PaymentMethod = request.PaymentMethod,
            PaymentStatus = paymentStatus,
            Amount = subtotal,
            CurrencyCode = "EGP",
            CreatedAtUtc = DateTimeOffset.UtcNow,
        };

        dbContext.Orders.Add(order);
        await dbContext.SaveChangesAsync();
        await transaction.CommitAsync();

        var responseItems = order.Items
            .Select(item => new OrderItemSummary(
                item.ProductId,
                item.ProductName,
                item.Quantity,
                item.UnitPrice,
                item.LineTotal))
            .ToList();

        return new CheckoutResult(
            order.Id,
            order.OrderStatus,
            order.Payment!.PaymentStatus,
            order.Subtotal,
            order.CurrencyCode,
            order.FullName,
            order.PhoneNumber,
            order.Country,
            order.City,
            order.StreetAddress,
            order.BuildingApartmentDetails,
            order.Payment.PaymentMethod,
            responseItems);
    }

    /// <summary>
    /// Decrements stock with one conditional UPDATE ("... WHERE StockQuantity >= quantity").
    /// If another order took the stock in the meantime, no row matches and the checkout fails,
    /// instead of the stock going negative.
    /// </summary>
    private async Task ReserveStockAsync(int productId, string productName, int quantity)
    {
        var updated = await dbContext.Products
            .Where(product => product.Id == productId && product.IsActive && product.StockQuantity >= quantity)
            .ExecuteUpdateAsync(setters => setters.SetProperty(product => product.StockQuantity, product => product.StockQuantity - quantity));

        if (updated == 0)
        {
            throw new BusinessRuleException($"'{productName}' no longer has enough stock. Please review your cart.");
        }
    }

    public async Task<OrderDetailsResponse?> GetOrderForUserAsync(Guid userId, int orderId)
    {
        var order = await dbContext.Orders
            .AsNoTracking()
            .Where(currentOrder => currentOrder.Id == orderId && currentOrder.UserId == userId)
            .Include(currentOrder => currentOrder.Payment)
            .Include(currentOrder => currentOrder.Items)
            .SingleOrDefaultAsync();

        return order is null ? null : ToDetailsResponse(order);
    }

    public async Task<IReadOnlyCollection<OrderDetailsResponse>> GetOrdersForUserAsync(Guid userId)
    {
        var orders = await dbContext.Orders
            .AsNoTracking()
            .Where(currentOrder => currentOrder.UserId == userId)
            .Include(currentOrder => currentOrder.Payment)
            .Include(currentOrder => currentOrder.Items)
            .OrderByDescending(currentOrder => currentOrder.Id)
            .ToListAsync();

        return orders.Select(ToDetailsResponse).ToList();
    }

    private static OrderDetailsResponse ToDetailsResponse(Order order)
    {
        var orderItems = order.Items
            .Select(item => new OrderItemSummary(
                item.ProductId,
                item.ProductName,
                item.Quantity,
                item.UnitPrice,
                item.LineTotal))
            .ToList();

        return new OrderDetailsResponse(
            order.Id,
            order.OrderStatus.ToString(),
            order.Payment?.PaymentStatus.ToString() ?? PaymentStatus.Pending.ToString(),
            order.Subtotal,
            order.CurrencyCode,
            order.FullName,
            order.PhoneNumber,
            order.Country,
            order.City,
            order.StreetAddress,
            order.BuildingApartmentDetails,
            order.Payment?.PaymentMethod.ToString() ?? PaymentMethod.CashOnDelivery.ToString(),
            order.CreatedAtUtc,
            orderItems);
    }
}
