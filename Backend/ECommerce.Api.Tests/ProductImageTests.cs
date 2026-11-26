using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Catalog;
using ECommerce.Api.Features.ProductImages;
using ECommerce.Api.Infrastructure.FileStorage;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ECommerce.Api.Tests;

/// <summary>Image validation, temporary uploads and attaching them to products.</summary>
public sealed class ProductImageTests : SqliteTestBase
{
    internal static readonly byte[] JpegBytes = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, 0x4A, 0x46, 0x49, 0x46, 0, 1, 2, 3];
    internal static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D];
    private static readonly ImageUploadOptions Options = new()
    {
        MaxFileSizeBytes = 1024, MaxFilesPerUpload = 3, MaxImagesPerProduct = 4, TemporaryUploadLifetimeHours = 24, MaxPendingUploadsPerUser = 6,
    };

    private readonly InMemoryFileStorage _storage = new();
    private readonly ManualTimeProvider _clock = new(DateTimeOffset.UtcNow);

    // ---------- Validation (unchanged rules) ----------

    [Fact]
    public async Task Validator_AcceptsRealJpeg_AndNormalizesJpegExtension()
    {
        var (extension, error) = await ImageUploadValidator.ValidateAsync(File("photo.JPEG", "image/jpeg", JpegBytes), Options);

        Assert.Null(error);
        Assert.Equal(".jpg", extension);
    }

    [Fact]
    public async Task Validator_RejectsFileWhoseBytesDontMatchItsExtension()
    {
        // A PNG renamed to .jpg: the extension and content type claim JPEG but the signature says otherwise.
        var (_, error) = await ImageUploadValidator.ValidateAsync(File("sneaky.jpg", "image/jpeg", PngBytes), Options);

        Assert.NotNull(error);
    }

    [Theory]
    [InlineData("script.exe", "application/octet-stream")]
    [InlineData("image.gif", "image/gif")]
    [InlineData("image.webp", "image/webp")]
    [InlineData("photo.jpg", "image/png")]
    public async Task Validator_RejectsDisallowedTypes(string fileName, string contentType)
    {
        var (_, error) = await ImageUploadValidator.ValidateAsync(File(fileName, contentType, JpegBytes), Options);

        Assert.NotNull(error);
    }

    [Fact]
    public async Task Validator_RejectsOversizedFile()
    {
        var big = JpegBytes.Concat(new byte[2048]).ToArray();

        var (_, error) = await ImageUploadValidator.ValidateAsync(File("big.jpg", "image/jpeg", big), Options);

        Assert.Contains("larger than", error);
    }

    // ---------- Temporary uploads ----------

    [Fact]
    public async Task Upload_StoresFilesPrivately_UnderGeneratedNames()
    {
        await using var context = CreateContext();
        var adminId = await SeedAdminAsync(context);

        var uploads = await Uploads(context).UploadAsync(adminId,
            [File("../../evil name.jpg", "image/jpeg", JpegBytes), File("second.png", "image/png", PngBytes)]);

        Assert.Equal(2, uploads.Count);
        Assert.Equal("evil name.jpg", uploads[0].FileName);                 // display name only, folders stripped
        Assert.All(_storage.Files.Keys, key => Assert.Matches("^temp/[0-9a-f]{32}\\.(jpg|png)$", key));
        Assert.Equal(2, await context.TemporaryUploads.CountAsync());
    }

    [Fact]
    public async Task Upload_SavesNothing_WhenAnyFileIsInvalid()
    {
        await using var context = CreateContext();
        var adminId = await SeedAdminAsync(context);

        await Assert.ThrowsAsync<RequestValidationException>(() => Uploads(context).UploadAsync(adminId,
            [File("good.jpg", "image/jpeg", JpegBytes), File("bad.jpg", "image/jpeg", PngBytes)]));

        Assert.Empty(_storage.Files);
        Assert.False(await context.TemporaryUploads.AnyAsync());
    }

    [Fact]
    public async Task Upload_LimitsUnsavedUploadsPerAdmin()
    {
        await using var context = CreateContext();
        var adminId = await SeedAdminAsync(context);
        var service = Uploads(context);
        await service.UploadAsync(adminId, [Jpeg(), Jpeg(), Jpeg()]);
        await service.UploadAsync(adminId, [Jpeg(), Jpeg(), Jpeg()]);

        var error = await Assert.ThrowsAsync<RequestValidationException>(() => service.UploadAsync(adminId, [Jpeg()]));

        Assert.Contains("too many unsaved uploads", error.Errors["Files"][0]);
    }

    [Fact]
    public async Task Delete_OnlyWorksForTheUploader()
    {
        await using var context = CreateContext();
        var adminId = await SeedAdminAsync(context);
        var otherAdminId = await SeedAdminAsync(context);
        var upload = Assert.Single(await Uploads(context).UploadAsync(adminId, [Jpeg()]));

        await Assert.ThrowsAsync<NotFoundException>(() => Uploads(context).DeleteAsync(otherAdminId, upload.Id));
        await Uploads(context).DeleteAsync(adminId, upload.Id);

        Assert.Empty(_storage.Files);
        Assert.False(await context.TemporaryUploads.AnyAsync());
    }

    [Fact]
    public async Task Cleanup_RemovesExpiredUploads_AndStrayFiles_ButKeepsFreshOnes()
    {
        await using var context = CreateContext();
        var adminId = await SeedAdminAsync(context);
        var old = Assert.Single(await Uploads(context).UploadAsync(adminId, [Jpeg()]));
        _clock.Now = _clock.Now.AddHours(25);
        var fresh = Assert.Single(await Uploads(context).UploadAsync(adminId, [Jpeg()]));
        // A file with no row, e.g. left behind by a crash.
        var stray = await _storage.SaveAsync(new MemoryStream(JpegBytes), StorageFolders.Temporary, ".jpg");
        _storage.Modified[stray] = DateTimeOffset.UtcNow.AddDays(-3);

        var deleted = await Uploads(context).DeleteExpiredAsync();

        Assert.Equal(2, deleted);
        Assert.Equal(fresh.Id, (await context.TemporaryUploads.SingleAsync()).Id);
        Assert.Single(_storage.Files);
        Assert.DoesNotContain(stray, _storage.Files.Keys);
        Assert.NotEqual(old.Id, fresh.Id);
    }

    // ---------- Creating a product with uploaded images ----------

    [Fact]
    public async Task CreateProduct_AttachesUploadsInOrder_WithTheChosenMainImage_AndRemovesTemporaryFiles()
    {
        await using var context = CreateContext();
        var adminId = await SeedAdminAsync(context);
        var uploads = await Uploads(context).UploadAsync(adminId, [Jpeg(), File("b.png", "image/png", PngBytes), Jpeg()]);

        var product = await Products(context).CreateAsync(adminId, NewProduct(
        [
            new ProductImageUploadRequest(uploads[0].Id),
            new ProductImageUploadRequest(uploads[1].Id, IsPrimary: true),
            new ProductImageUploadRequest(uploads[2].Id),
        ]));

        Assert.Equal(3, product.Images.Count);
        Assert.EndsWith(".png", Assert.Single(product.Images, image => image.IsPrimary).Url);
        Assert.All(_storage.Files.Keys, key => Assert.StartsWith("products/", key)); // temp copies are gone
        Assert.Equal(3, _storage.Files.Count);
        Assert.False(await context.TemporaryUploads.AnyAsync());
    }

    [Fact]
    public async Task CreateProduct_WithoutAMainImageChoice_UsesTheFirstImage()
    {
        await using var context = CreateContext();
        var adminId = await SeedAdminAsync(context);
        var uploads = await Uploads(context).UploadAsync(adminId, [Jpeg(), Jpeg()]);

        var product = await Products(context).CreateAsync(adminId, NewProduct(uploads.Select(u => new ProductImageUploadRequest(u.Id)).ToList()));

        Assert.True(product.Images.Single(image => image.SortOrder == 0).IsPrimary);
    }

    [Fact]
    public async Task CreateProduct_CannotUseAnotherAdminsUploads()
    {
        await using var context = CreateContext();
        var adminId = await SeedAdminAsync(context);
        var otherAdminId = await SeedAdminAsync(context);
        var theirs = Assert.Single(await Uploads(context).UploadAsync(otherAdminId, [Jpeg()]));

        await Assert.ThrowsAsync<RequestValidationException>(() => Products(context).CreateAsync(adminId, NewProduct([new ProductImageUploadRequest(theirs.Id)])));

        Assert.False(await context.Products.AnyAsync());
        Assert.True(await context.TemporaryUploads.AnyAsync(u => u.Id == theirs.Id)); // untouched
    }

    [Fact]
    public async Task CreateProduct_RejectsExpiredUploads()
    {
        await using var context = CreateContext();
        var adminId = await SeedAdminAsync(context);
        var upload = Assert.Single(await Uploads(context).UploadAsync(adminId, [Jpeg()]));
        _clock.Now = _clock.Now.AddHours(25);

        await Assert.ThrowsAsync<RequestValidationException>(() => Products(context).CreateAsync(adminId, NewProduct([new ProductImageUploadRequest(upload.Id)])));
    }

    [Fact]
    public async Task FailedCreation_LeavesNoProductAndNoCopiedFiles_AndTheUploadsCanBeRetried()
    {
        await using var context = CreateContext();
        var adminId = await SeedAdminAsync(context);
        var uploads = await Uploads(context).UploadAsync(adminId, [Jpeg(), Jpeg()]);
        var images = uploads.Select(u => new ProductImageUploadRequest(u.Id)).ToList();

        // The second copy fails halfway (e.g. disk full).
        var copies = 0;
        var flaky = new FlakyStorage(_storage, () => ++copies == 2);
        await Assert.ThrowsAsync<IOException>(() => Products(context, flaky).CreateAsync(adminId, NewProduct(images)));

        context.ChangeTracker.Clear();
        Assert.False(await context.Products.AnyAsync());
        Assert.All(_storage.Files.Keys, key => Assert.StartsWith("temp/", key)); // the first copy was removed
        Assert.Equal(2, await context.TemporaryUploads.CountAsync());

        var retried = await Products(context).CreateAsync(adminId, NewProduct(images));
        Assert.Equal(2, retried.Images.Count);
    }

    [Fact]
    public async Task EditPage_AddsUploadsToAnExistingProduct_KeepingItsMainImage()
    {
        await using var context = CreateContext();
        var adminId = await SeedAdminAsync(context);
        var first = await Uploads(context).UploadAsync(adminId, [Jpeg()]);
        var product = await Products(context).CreateAsync(adminId, NewProduct([new ProductImageUploadRequest(first[0].Id)]));
        var more = await Uploads(context).UploadAsync(adminId, [Jpeg(), Jpeg()]);

        var images = await Images(context).AddUploadsAsync(adminId, product.Id,
            more.Select(u => new ProductImageUploadRequest(u.Id, IsPrimary: true)).Take(1).Concat([new ProductImageUploadRequest(more[1].Id)]).ToList());

        Assert.Equal(3, images.Count);
        Assert.Equal(product.Images[0].Id, Assert.Single(images, image => image.IsPrimary).Id);
    }

    [Fact]
    public async Task SetPrimary_MovesPrimaryFlag_AndDeletePrimaryPromotesNext()
    {
        await using var context = CreateContext();
        var adminId = await SeedAdminAsync(context);
        var uploads = await Uploads(context).UploadAsync(adminId, [Jpeg(), Jpeg()]);
        var product = await Products(context).CreateAsync(adminId, NewProduct(uploads.Select(u => new ProductImageUploadRequest(u.Id)).ToList()));
        var second = product.Images.Single(image => !image.IsPrimary);

        var afterSet = await Images(context).SetPrimaryAsync(product.Id, second.Id);
        Assert.Equal(second.Id, Assert.Single(afterSet, image => image.IsPrimary).Id);

        var afterDelete = await Images(context).DeleteAsync(product.Id, second.Id);
        Assert.True(Assert.Single(afterDelete).IsPrimary);
        Assert.Single(_storage.Files);
    }

    [Fact]
    public async Task PerProductImageLimit_IsEnforced()
    {
        await using var context = CreateContext();
        var adminId = await SeedAdminAsync(context);
        var uploads = (await Uploads(context).UploadAsync(adminId, [Jpeg(), Jpeg(), Jpeg()]))
            .Concat(await Uploads(context).UploadAsync(adminId, [Jpeg(), Jpeg()]))
            .Select(u => new ProductImageUploadRequest(u.Id)).ToList();

        await Assert.ThrowsAsync<RequestValidationException>(() => Products(context).CreateAsync(adminId, NewProduct(uploads)));
    }

    // ---------- Helpers ----------

    private TemporaryUploadService Uploads(ECommerceDbContext context) =>
        new(context, _storage, Microsoft.Extensions.Options.Options.Create(Options), _clock);

    private ProductImageService Images(ECommerceDbContext context, IFileStorage? storage = null) =>
        new(context, storage ?? _storage, Microsoft.Extensions.Options.Options.Create(Options), _clock, NullLogger<ProductImageService>.Instance);

    private ProductAdminService Products(ECommerceDbContext context, IFileStorage? storage = null) =>
        new(context, new ProductCatalogService(context), Images(context, storage), storage ?? _storage, NullLogger<ProductAdminService>.Instance);

    private static ProductUpsertRequest NewProduct(IReadOnlyList<ProductImageUploadRequest> images) =>
        new("Gallery Product", "A product with several photos.", 250m, 5, Category.GeneralCategoryId, Images: images);

    private static async Task<Guid> SeedAdminAsync(ECommerceDbContext context)
    {
        var admin = TestData.User($"{Guid.NewGuid():N}@example.com");
        context.Users.Add(admin);
        await context.SaveChangesAsync();
        return admin.Id;
    }

    private static FormFile Jpeg() => File("photo.jpg", "image/jpeg", JpegBytes);

    internal static FormFile File(string name, string contentType, byte[] bytes) =>
        new(new MemoryStream(bytes), 0, bytes.Length, "files", name)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType,
        };

    /// <summary>Wraps the in-memory storage and fails a copy when told to.</summary>
    private sealed class FlakyStorage(InMemoryFileStorage inner, Func<bool> failThisCopy) : IFileStorage
    {
        public Task<string> SaveAsync(Stream content, string folder, string extension, CancellationToken cancellationToken = default) => inner.SaveAsync(content, folder, extension, cancellationToken);
        public Task<string> CopyAsync(string sourceKey, string destinationFolder, CancellationToken cancellationToken = default) =>
            failThisCopy() ? throw new IOException("Disk full.") : inner.CopyAsync(sourceKey, destinationFolder, cancellationToken);
        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default) => inner.DeleteAsync(storageKey, cancellationToken);
        public Task<IReadOnlyList<StoredFile>> ListAsync(string folder, CancellationToken cancellationToken = default) => inner.ListAsync(folder, cancellationToken);
        public string GetPublicUrl(string storageKey) => inner.GetPublicUrl(storageKey);
    }
}
