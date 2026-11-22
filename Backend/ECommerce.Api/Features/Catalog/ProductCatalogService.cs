using System.ComponentModel.DataAnnotations;
using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Features.Catalog;

public enum ProductSort
{
    Newest,
    PriceAsc,
    PriceDesc,
    Name,
}

/// <summary>Bound from the query string, e.g. /api/products?search=lamp&amp;categoryId=2&amp;onSale=true&amp;sort=priceAsc</summary>
public sealed class ProductQuery : IValidatableObject
{
    [StringLength(100, ErrorMessage = "Search must be 100 characters or fewer.")]
    public string? Search { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Category is invalid.")]
    public int? CategoryId { get; set; }

    [Range(0, 1_000_000, ErrorMessage = "Minimum price must be between 0 and 1,000,000.")]
    public decimal? MinPrice { get; set; }

    [Range(0, 1_000_000, ErrorMessage = "Maximum price must be between 0 and 1,000,000.")]
    public decimal? MaxPrice { get; set; }

    public bool? InStock { get; set; }
    public bool? OnSale { get; set; }
    public ProductSort Sort { get; set; } = ProductSort.Newest;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MinPrice is not null && MaxPrice is not null && MinPrice > MaxPrice)
        {
            yield return new ValidationResult("Minimum price can't be greater than maximum price.", [nameof(MinPrice)]);
        }
    }
}

public sealed record CategorySummary(int Id, string Name);

public sealed record ProductImageResponse(int Id, string Url, bool IsPrimary, int SortOrder);

public sealed record ProductListItemResponse(
    int Id,
    string Name,
    string Description,
    decimal Price,
    decimal FinalPrice,
    decimal? DiscountPercent,
    decimal? DiscountAmount,
    bool IsOnSale,
    string CurrencyCode,
    int StockQuantity,
    bool IsInStock,
    bool IsActive,
    CategorySummary Category,
    string? PrimaryImageUrl);

public sealed record ProductDetailsResponse(
    int Id,
    string Name,
    string Description,
    decimal Price,
    decimal FinalPrice,
    decimal? DiscountPercent,
    decimal? DiscountAmount,
    bool IsOnSale,
    string CurrencyCode,
    int StockQuantity,
    bool IsInStock,
    bool IsActive,
    CategorySummary Category,
    string? PrimaryImageUrl,
    IReadOnlyList<ProductImageResponse> Images);

public interface IProductCatalogService
{
    Task<IReadOnlyList<ProductListItemResponse>> SearchAsync(ProductQuery query, bool includeInactive);
    Task<ProductDetailsResponse?> GetDetailsAsync(int id, bool includeInactive);
}

public sealed class ProductCatalogService(ECommerceDbContext dbContext) : IProductCatalogService
{
    public async Task<IReadOnlyList<ProductListItemResponse>> SearchAsync(ProductQuery query, bool includeInactive)
    {
        var products = dbContext.Products.AsNoTracking();

        if (!includeInactive)
        {
            products = products.Where(product => product.IsActive);
        }

        // Query-string values don't go through the JSON trimming converter, so trim here.
        var search = TextNormalizer.TrimToNull(query.Search);
        if (search is not null)
        {
            // SQLite LIKE is case-insensitive for ASCII. Escape % and _ so they're matched literally.
            var pattern = $"%{search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            products = products.Where(product => EF.Functions.Like(product.Name, pattern, "\\"));
        }

        if (query.CategoryId is not null)
        {
            products = products.Where(product => product.CategoryId == query.CategoryId);
        }

        if (query.MinPrice is not null)
        {
            products = products.Where(product => product.FinalPrice >= query.MinPrice.Value);
        }

        if (query.MaxPrice is not null)
        {
            products = products.Where(product => product.FinalPrice <= query.MaxPrice.Value);
        }

        if (query.InStock == true)
        {
            products = products.Where(product => product.StockQuantity > 0);
        }

        if (query.OnSale == true)
        {
            products = products.Where(product => product.DiscountPercent != null || product.DiscountAmount != null);
        }

        products = query.Sort switch
        {
            ProductSort.PriceAsc => products.OrderBy(product => product.FinalPrice).ThenBy(product => product.Id),
            ProductSort.PriceDesc => products.OrderByDescending(product => product.FinalPrice).ThenBy(product => product.Id),
            ProductSort.Name => products.OrderBy(product => product.Name).ThenBy(product => product.Id),
            _ => products.OrderByDescending(product => product.Id),
        };

        // A projection: EF builds one SQL query that also fetches the category and primary image (no N+1).
        return await products
            .Select(product => new ProductListItemResponse(
                product.Id,
                product.Name,
                product.Description,
                product.Price,
                product.FinalPrice,
                product.DiscountPercent,
                product.DiscountAmount,
                product.DiscountPercent != null || product.DiscountAmount != null,
                product.CurrencyCode,
                product.StockQuantity,
                product.StockQuantity > 0,
                product.IsActive,
                new CategorySummary(product.Category.Id, product.Category.Name),
                product.Images.Where(image => image.IsPrimary).Select(image => image.Url).FirstOrDefault()))
            .ToListAsync();
    }

    public async Task<ProductDetailsResponse?> GetDetailsAsync(int id, bool includeInactive)
    {
        return await dbContext.Products
            .AsNoTracking()
            .Where(product => product.Id == id && (includeInactive || product.IsActive))
            .Select(product => new ProductDetailsResponse(
                product.Id,
                product.Name,
                product.Description,
                product.Price,
                product.FinalPrice,
                product.DiscountPercent,
                product.DiscountAmount,
                product.DiscountPercent != null || product.DiscountAmount != null,
                product.CurrencyCode,
                product.StockQuantity,
                product.StockQuantity > 0,
                product.IsActive,
                new CategorySummary(product.Category.Id, product.Category.Name),
                product.Images.Where(image => image.IsPrimary).Select(image => image.Url).FirstOrDefault(),
                product.Images
                    .OrderByDescending(image => image.IsPrimary)
                    .ThenBy(image => image.SortOrder)
                    .ThenBy(image => image.Id)
                    .Select(image => new ProductImageResponse(image.Id, image.Url, image.IsPrimary, image.SortOrder))
                    .ToList()))
            .SingleOrDefaultAsync();
    }
}
