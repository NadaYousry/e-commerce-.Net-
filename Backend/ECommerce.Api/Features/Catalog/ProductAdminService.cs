using System.ComponentModel.DataAnnotations;
using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.ProductImages;
using ECommerce.Api.Infrastructure.FileStorage;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Features.Catalog;

// Only the fields listed here can be set by the client; Id, FinalPrice etc. can't be over-posted.
public sealed record ProductUpsertRequest(
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Name must be between 2 and 200 characters.")]
    string Name,
    [Required(ErrorMessage = "Description is required.")]
    [StringLength(2000, MinimumLength = 10, ErrorMessage = "Description must be between 10 and 2000 characters.")]
    string Description,
    [Range(0.01, 1_000_000, ErrorMessage = "Price must be between 0.01 and 1,000,000.")]
    decimal Price,
    [Range(0, 100_000, ErrorMessage = "Stock must be a whole number between 0 and 100,000.")]
    int StockQuantity,
    [Range(1, int.MaxValue, ErrorMessage = "Choose a category.")]
    int CategoryId,
    decimal? DiscountPercent = null,
    decimal? DiscountAmount = null,
    bool IsActive = true,
    // Create only: images uploaded beforehand (POST /api/admin/uploads/images), in display order.
    // When editing, images are managed with the /api/admin/products/{id}/images endpoints instead.
    IReadOnlyList<ProductImageUploadRequest>? Images = null);

public interface IProductAdminService
{
    Task<ProductDetailsResponse> CreateAsync(Guid adminId, ProductUpsertRequest request);
    Task<ProductDetailsResponse> UpdateAsync(int productId, ProductUpsertRequest request);
    Task DeleteAsync(int productId);
}

public sealed class ProductAdminService(
    ECommerceDbContext dbContext,
    IProductCatalogService catalogService,
    IProductImageService imageService,
    IFileStorage fileStorage,
    ILogger<ProductAdminService> logger) : IProductAdminService
{
    /// <summary>
    /// Creates the product and attaches its uploaded images as one unit:
    ///   1. product row + image rows + "temporary upload used" are saved in ONE database transaction;
    ///   2. the image files are copied to permanent storage before that transaction commits;
    ///   3. if anything fails, the copies are deleted and the temporary uploads stay valid for a retry;
    ///   4. only after the commit are the temporary files deleted.
    /// </summary>
    public async Task<ProductDetailsResponse> CreateAsync(Guid adminId, ProductUpsertRequest request)
    {
        await ValidateAsync(request);

        var product = new Product
        {
            Name = request.Name.Trim(),
            Description = request.Description.Trim(),
            StockQuantity = request.StockQuantity,
            CategoryId = request.CategoryId,
            IsActive = request.IsActive,
        };
        product.SetPricing(request.Price, request.DiscountPercent, request.DiscountAmount);

        var files = new FileChangeSet(fileStorage, logger);
        try
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync();
            dbContext.Products.Add(product);
            await imageService.StageUploadsAsync(adminId, product, request.Images ?? [], files);
            await dbContext.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            await files.RollbackAsync();
            throw;
        }

        await files.CommitAsync();
        return (await catalogService.GetDetailsAsync(product.Id, includeInactive: true))!;
    }

    public async Task<ProductDetailsResponse> UpdateAsync(int productId, ProductUpsertRequest request)
    {
        var product = await dbContext.Products.FindAsync(productId) ?? throw new NotFoundException("Product not found.");
        await ValidateAsync(request);

        product.Name = request.Name.Trim();
        product.Description = request.Description.Trim();
        product.StockQuantity = request.StockQuantity;
        product.CategoryId = request.CategoryId;
        product.IsActive = request.IsActive;
        product.SetPricing(request.Price, request.DiscountPercent, request.DiscountAmount);
        await dbContext.SaveChangesAsync();

        return (await catalogService.GetDetailsAsync(productId, includeInactive: true))!;
    }

    public async Task DeleteAsync(int productId)
    {
        var product = await dbContext.Products.Include(p => p.Images).SingleOrDefaultAsync(p => p.Id == productId)
            ?? throw new NotFoundException("Product not found.");

        // Order history references products, so ordered products can only be hidden, not removed.
        if (await dbContext.OrderItems.AnyAsync(item => item.ProductId == productId))
        {
            throw new BusinessRuleException($"'{product.Name}' appears in existing orders and can't be deleted. Mark it as inactive to hide it from the store instead.");
        }

        var files = new FileChangeSet(fileStorage, logger);
        foreach (var image in product.Images.Where(image => image.StorageKey is not null))
        {
            files.DeleteAfterCommit(image.StorageKey!);
        }

        // Image rows (and cart lines) are removed by the database's cascade delete.
        dbContext.Products.Remove(product);
        await dbContext.SaveChangesAsync();
        await files.CommitAsync();
    }

    private async Task ValidateAsync(ProductUpsertRequest request)
    {
        var errors = ProductPricing.Validate(request.Price, request.DiscountPercent, request.DiscountAmount);
        if (!await dbContext.Categories.AnyAsync(category => category.Id == request.CategoryId))
        {
            errors[nameof(ProductUpsertRequest.CategoryId)] = ["Choose an existing category."];
        }

        if (errors.Count > 0)
        {
            throw new RequestValidationException(errors);
        }
    }
}
