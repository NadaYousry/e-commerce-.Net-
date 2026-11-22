using ECommerce.Api.Data;
using ECommerce.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Services;

public interface IProductImageService
{
    Task<IReadOnlyList<ProductImageResponse>> AddImagesAsync(int productId, IReadOnlyList<IFormFile> files, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ProductImageResponse>> SetPrimaryAsync(int productId, int imageId);
    Task<IReadOnlyList<ProductImageResponse>> DeleteAsync(int productId, int imageId);
}

public sealed class ProductImageService(
    ECommerceDbContext dbContext,
    IFileStorage fileStorage,
    IOptions<ImageUploadOptions> uploadOptions) : IProductImageService
{
    private const string Folder = "products";
    private readonly ImageUploadOptions _options = uploadOptions.Value;

    public async Task<IReadOnlyList<ProductImageResponse>> AddImagesAsync(int productId, IReadOnlyList<IFormFile> files, CancellationToken cancellationToken = default)
    {
        if (files.Count == 0)
        {
            throw new RequestValidationException("Files", "Choose at least one image to upload.");
        }

        if (files.Count > _options.MaxFilesPerUpload)
        {
            throw new RequestValidationException("Files", $"You can upload up to {_options.MaxFilesPerUpload} images at a time.");
        }

        if (!await dbContext.Products.AnyAsync(product => product.Id == productId, cancellationToken))
        {
            throw new NotFoundException("Product not found.");
        }

        var existing = await dbContext.ProductImages
            .Where(image => image.ProductId == productId)
            .Select(image => new { image.IsPrimary, image.SortOrder })
            .ToListAsync(cancellationToken);

        if (existing.Count + files.Count > _options.MaxImagesPerProduct)
        {
            throw new RequestValidationException("Files", $"A product can have at most {_options.MaxImagesPerProduct} images. It has {existing.Count}.");
        }

        // Validate every file before saving any, so a bad file doesn't leave half an upload behind.
        var extensions = new List<string>();
        var errors = new List<string>();
        foreach (var file in files)
        {
            var (extension, error) = await ImageUploadValidator.ValidateAsync(file, _options);
            if (error is not null)
            {
                errors.Add(error);
            }
            else
            {
                extensions.Add(extension!);
            }
        }

        if (errors.Count > 0)
        {
            throw new RequestValidationException(new Dictionary<string, string[]> { ["Files"] = errors.ToArray() });
        }

        var savedKeys = new List<string>();
        try
        {
            var nextSortOrder = existing.Count == 0 ? 0 : existing.Max(image => image.SortOrder) + 1;
            var needsPrimary = !existing.Any(image => image.IsPrimary);

            for (var index = 0; index < files.Count; index++)
            {
                await using var stream = files[index].OpenReadStream();
                var key = await fileStorage.SaveAsync(stream, Folder, extensions[index], cancellationToken);
                savedKeys.Add(key);

                dbContext.ProductImages.Add(new ProductImage
                {
                    ProductId = productId,
                    Url = fileStorage.GetPublicUrl(key),
                    StorageKey = key,
                    IsPrimary = needsPrimary && index == 0,
                    SortOrder = nextSortOrder + index,
                });
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            // The database rejected the change (or a later file failed): don't leave orphaned files on disk.
            foreach (var key in savedKeys)
            {
                await fileStorage.DeleteAsync(key, CancellationToken.None);
            }

            throw;
        }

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

        await using var transaction = await dbContext.Database.BeginTransactionAsync();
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
