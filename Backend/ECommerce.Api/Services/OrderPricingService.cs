using System.ComponentModel.DataAnnotations;
using ECommerce.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Services;

public sealed record CartQuoteRequest(
    [Required(ErrorMessage = "Cart items are required.")]
    [MaxLength(100, ErrorMessage = "A cart can contain at most 100 different products.")]
    IReadOnlyCollection<CheckoutLineRequest> Items);

public static class CartLineIssues
{
    public const string Unavailable = "Unavailable";
    public const string OutOfStock = "OutOfStock";
    public const string InsufficientStock = "InsufficientStock";
}

public sealed record QuoteLine(
    int ProductId,
    string ProductName,
    string? ImageUrl,
    decimal UnitPrice,
    decimal FinalUnitPrice,
    int Quantity,
    int AvailableStock,
    decimal LineTotal,
    string? Issue,
    string? IssueMessage);

public sealed record CartQuoteResponse(
    IReadOnlyList<QuoteLine> Lines,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal DeliveryFee,
    decimal Total,
    decimal? FreeDeliveryThreshold,
    decimal AmountUntilFreeDelivery,
    string CurrencyCode,
    bool HasIssues);

public interface IOrderPricingService
{
    /// <summary>
    /// Prices cart lines from the database (never from client-sent prices) and flags lines that can't be bought.
    /// Lines with an issue are excluded from the totals.
    /// </summary>
    Task<CartQuoteResponse> QuoteAsync(IEnumerable<CheckoutLineRequest> items);
}

public sealed class OrderPricingService(ECommerceDbContext dbContext, IDeliveryFeeCalculator deliveryFeeCalculator) : IOrderPricingService
{
    public async Task<CartQuoteResponse> QuoteAsync(IEnumerable<CheckoutLineRequest> items)
    {
        var requested = items
            .GroupBy(item => item.ProductId)
            .Select(group => new { ProductId = group.Key, Quantity = group.Sum(item => item.Quantity) })
            .ToList();

        var productIds = requested.Select(item => item.ProductId).ToList();
        var products = await dbContext.Products
            .AsNoTracking()
            .Where(product => productIds.Contains(product.Id))
            .Select(product => new
            {
                product.Id,
                product.Name,
                product.IsActive,
                product.Price,
                product.FinalPrice,
                product.StockQuantity,
                ImageUrl = product.Images.Where(image => image.IsPrimary).Select(image => image.Url).FirstOrDefault(),
            })
            .ToDictionaryAsync(product => product.Id);

        var lines = new List<QuoteLine>();
        foreach (var item in requested)
        {
            if (!products.TryGetValue(item.ProductId, out var product) || !product.IsActive)
            {
                lines.Add(new QuoteLine(item.ProductId, product?.Name ?? "Unavailable product", product?.ImageUrl, 0, 0, item.Quantity, 0, 0,
                    CartLineIssues.Unavailable, "This product is no longer available."));
                continue;
            }

            string? issue = null;
            string? message = null;
            if (product.StockQuantity == 0)
            {
                (issue, message) = (CartLineIssues.OutOfStock, "Out of stock.");
            }
            else if (item.Quantity > product.StockQuantity)
            {
                (issue, message) = (CartLineIssues.InsufficientStock, $"Only {product.StockQuantity} left in stock.");
            }

            lines.Add(new QuoteLine(
                product.Id,
                product.Name,
                product.ImageUrl,
                product.Price,
                product.FinalPrice,
                item.Quantity,
                product.StockQuantity,
                issue is null ? product.FinalPrice * item.Quantity : 0,
                issue,
                message));
        }

        var valid = lines.Where(line => line.Issue is null).ToList();
        var subtotal = valid.Sum(line => line.UnitPrice * line.Quantity);
        var discountTotal = valid.Sum(line => (line.UnitPrice - line.FinalUnitPrice) * line.Quantity);
        var merchandiseTotal = subtotal - discountTotal;
        var delivery = deliveryFeeCalculator.Calculate(merchandiseTotal);

        return new CartQuoteResponse(
            lines,
            subtotal,
            discountTotal,
            delivery.Fee,
            merchandiseTotal + delivery.Fee,
            delivery.FreeDeliveryThreshold,
            delivery.AmountUntilFreeDelivery,
            "EGP",
            lines.Any(line => line.Issue is not null));
    }
}
