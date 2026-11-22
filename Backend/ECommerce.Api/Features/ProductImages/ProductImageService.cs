using System.ComponentModel.DataAnnotations;
using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Catalog;
using ECommerce.Api.Infrastructure.FileStorage;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Features.ProductImages;

/// <summary>One uploaded image to attach to a product, in display order.</summary>
public sealed record ProductImageUploadRequest(Guid UploadId, bool IsPrimary = false);

public sealed record AttachImagesRequest(
    [Required(ErrorMessage = "Choose at least one image.")]
    [MinLength(1, ErrorMessage = "Choose at least one image.")]
    IReadOnlyList<ProductImageUploadRequest> Images);

public interface IProductImageService
{
    /// <summary>
    /// Copies the admin's temporary uploads into permanent product storage and adds the image rows to
    /// <paramref name="product"/> (not saved yet: the caller saves them in its own transaction).
    /// Files it creates are recorded in <paramref name="files"/>, so the caller can undo them if saving fails.
    /// </summary>
    Task StageUploadsAsync(Guid userId, Product product, IReadOnlyList<ProductImageUploadRequest> images, FileChangeSet files);

    /// <summary>Edit page: attaches uploaded images to an existing product.</summary>
    Task<IReadOnlyList<ProductImageResponse>> AddUploadsAsync(Guid userId, int productId, IReadOnlyList<ProductImageUploadRequest> images);

    Task<IReadOnlyList<ProductImageResponse>> SetPrimaryAsync(int productId, int imageId);
    Task<IReadOnlyList<ProductImageResponse>> DeleteAsync(int productId, int imageId);
}

public sealed class ProductImageService(
    ECommerceDbContext dbContext,
    IFileStorage fileStorage,
    IOptions<ImageUploadOptions> uploadOptions,
    TimeProvider timeProvider,
    ILogger<ProductImageService> logger) : IProductImageService
{
    private readonly ImageUploadOptions _options = uploadOptions.Value;

    public async Task StageUploadsAsync(Guid userId, Product product, IReadOnlyList<ProductImageUploadRequest> images, FileChangeSet files)
    {
        if (images.Count == 0)
        {
            return;
        }

        var ids = images.Select(image => image.UploadId).ToList();
        if (ids.Distinct().Count() != ids.Count)
        {
            throw new RequestValidationException("Images", "The same image was added twice.");
        }

        if (images.Count(image => image.IsPrimary) > 1)
        {
            throw new RequestValidationException("Images", "Choose only one main image.");
        }

        if (product.Images.Count + images.Count > _options.MaxImagesPerProduct)
        {
            throw new RequestValidationException("Images", $"A product can have at most {_options.MaxImagesPerProduct} images. It has {product.Images.Count}.");
        }

        // Only this admin's own, unexpired uploads count. An id from someone else's upload is treated exactly like
        // an unknown id, so ids can't be used to grab (or even detect) other admins' files.
        var now = timeProvider.GetUtcNow();
        var uploads = await dbContext.TemporaryUploads
            .Where(upload => ids.Contains(upload.Id) && upload.UploadedByUserId == userId && upload.ExpiresAtUtc > now)
            .ToDictionaryAsync(upload => upload.Id);
        if (uploads.Count != ids.Count)
        {
            throw new RequestValidationException("Images", "Some images are no longer available (they expired or were removed). Please upload them again.");
        }

        // A product without a main image gets one: the image marked as main, or else the first one.
        // A product that already has one keeps it (the admin can change it with "Make main image").
        var needsPrimary = !product.Images.Any(image => image.IsPrimary);
        var primaryIndex = Math.Max(0, images.ToList().FindIndex(image => image.IsPrimary));
        var nextSortOrder = product.Images.Count == 0 ? 0 : product.Images.Max(image => image.SortOrder) + 1;

        for (var index = 0; index < images.Count; index++)
        {
            var upload = uploads[images[index].UploadId];
            // Copy (not move): if the database save fails, the temporary upload is still intact for a retry.
            var key = await fileStorage.CopyAsync(upload.StorageKey, StorageFolders.Products);
            files.Created(key);
            product.Images.Add(new ProductImage
            {
                Url = fileStorage.GetPublicUrl(key),
                StorageKey = key,
                IsPrimary = needsPrimary && index == primaryIndex,
                SortOrder = nextSortOrder + index,
            });

            dbContext.TemporaryUploads.Remove(upload);
            files.DeleteAfterCommit(upload.StorageKey);
        }
    }

    public async Task<IReadOnlyList<ProductImageResponse>> AddUploadsAsync(Guid userId, int productId, IReadOnlyList<ProductImageUploadRequest> images)
    {
        var files = new FileChangeSet(fileStorage, logger);
        try
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync();
            var product = await dbContext.Products.Include(p => p.Images).SingleOrDefaultAsync(p => p.Id == productId)
                ?? throw new NotFoundException("Product not found.");

            await StageUploadsAsync(userId, product, images, files);
            await dbContext.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            await files.RollbackAsync();
            throw;
        }

        await files.CommitAsync();
        return await GetImagesAsync(productId);
    }

    public async Task<IReadOnlyList<ProductImageResponse>> SetPrimaryAsync(int productId, int imageId)
    {
        var images = await dbContext.ProductImages.Where(image => image.ProductId == productId).ToListAsync();
        var target = images.SingleOrDefault(image => image.Id == imageId)
            ?? throw new NotFoundException("Image not found.");

        if (!target.IsPrimary)
        {
            // Two saves in a fixed order inside one transaction: clear the old primary first,
            // so the "one primary image per product" unique index is never violated.
            await using var transaction = await dbContext.Database.BeginTransactionAsync();
            foreach (var image in images.Where(image => image.IsPrimary))
            {
                image.IsPrimary = false;
            }

            await dbContext.SaveChangesAsync();
            target.IsPrimary = true;
            await dbContext.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        return await GetImagesAsync(productId);
    }

    public async Task<IReadOnlyList<ProductImageResponse>> DeleteAsync(int productId, int imageId)
    {
        var image = await dbContext.ProductImages.SingleOrDefaultAsync(image => image.Id == imageId && image.ProductId == productId)
            ?? throw new NotFoundException("Image not found.");

        await using (var transaction = await dbContext.Database.BeginTransactionAsync())
        {
            dbContext.ProductImages.Remove(image);
            await dbContext.SaveChangesAsync();

            if (image.IsPrimary)
            {
                // Promote the next image so the product keeps a main image.
                var next = await dbContext.ProductImages
                    .Where(candidate => candidate.ProductId == productId)
                    .OrderBy(candidate => candidate.SortOrder)
                    .ThenBy(candidate => candidate.Id)
                    .FirstOrDefaultAsync();
                if (next is not null)
                {
                    next.IsPrimary = true;
                    await dbContext.SaveChangesAsync();
                }
            }

            await transaction.CommitAsync();
        }

        // Delete the file only after the database change is committed.
        if (image.StorageKey is not null)
        {
            await fileStorage.DeleteAsync(image.StorageKey);
        }

        return await GetImagesAsync(productId);
    }

    private async Task<IReadOnlyList<ProductImageResponse>> GetImagesAsync(int productId) =>
        await dbContext.ProductImages
            .AsNoTracking()
            .Where(image => image.ProductId == productId)
            .OrderByDescending(image => image.IsPrimary)
            .ThenBy(image => image.SortOrder)
            .ThenBy(image => image.Id)
            .Select(image => new ProductImageResponse(image.Id, image.Url, image.IsPrimary, image.SortOrder))
            .ToListAsync();
}
