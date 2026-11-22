using ECommerce.Api.Data;
using ECommerce.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Tests;

public sealed class ProductImageTests : SqliteTestBase
{
    private static readonly byte[] JpegBytes = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10, 0x4A, 0x46, 0x49, 0x46, 0, 1, 2, 3];
    private static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D];
    private static readonly ImageUploadOptions Options = new() { MaxFileSizeBytes = 1024, MaxFilesPerUpload = 3, MaxImagesPerProduct = 4 };
    private readonly InMemoryFileStorage _storage = new();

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

    [Fact]
    public async Task AddImages_FirstUploadBecomesPrimary_AndUsesGeneratedFileNames()
    {
        await using var context = CreateContext();
        var productId = await SeedProductAsync(context);

        var images = await CreateService(context).AddImagesAsync(productId,
            [File("../../evil name.jpg", "image/jpeg", JpegBytes), File("second.png", "image/png", PngBytes)]);

        Assert.Equal(2, images.Count);
        Assert.True(images[0].IsPrimary);
        Assert.Single(images, image => image.IsPrimary);
        Assert.All(_storage.Files.Keys, key => Assert.Matches("^products/[0-9a-f]{32}\\.(jpg|png)$", key));
    }

    [Fact]
    public async Task AddImages_SavesNothing_WhenAnyFileIsInvalid()
    {
        await using var context = CreateContext();
        var productId = await SeedProductAsync(context);

        await Assert.ThrowsAsync<RequestValidationException>(() => CreateService(context).AddImagesAsync(productId,
            [File("good.jpg", "image/jpeg", JpegBytes), File("bad.jpg", "image/jpeg", PngBytes)]));

        Assert.Empty(_storage.Files);
        Assert.False(await context.ProductImages.AnyAsync());
    }

    [Fact]
    public async Task SetPrimary_MovesPrimaryFlag_AndDeletePrimaryPromotesNext()
    {
        await using var context = CreateContext();
        var productId = await SeedProductAsync(context);
        var service = CreateService(context);
        var images = await service.AddImagesAsync(productId,
            [File("a.jpg", "image/jpeg", JpegBytes), File("b.jpg", "image/jpeg", JpegBytes)]);
        var second = images.Single(image => !image.IsPrimary);

        var afterSet = await service.SetPrimaryAsync(productId, second.Id);
        Assert.Equal(second.Id, Assert.Single(afterSet, image => image.IsPrimary).Id);

        var afterDelete = await service.DeleteAsync(productId, second.Id);
        Assert.True(Assert.Single(afterDelete).IsPrimary);
        Assert.Single(_storage.Files);
    }

    [Fact]
    public async Task AddImages_EnforcesPerProductLimit()
    {
        await using var context = CreateContext();
        var productId = await SeedProductAsync(context);
        var service = CreateService(context);
        await service.AddImagesAsync(productId, [File("1.jpg", "image/jpeg", JpegBytes), File("2.jpg", "image/jpeg", JpegBytes), File("3.jpg", "image/jpeg", JpegBytes)]);

        await Assert.ThrowsAsync<RequestValidationException>(() => service.AddImagesAsync(productId,
            [File("4.jpg", "image/jpeg", JpegBytes), File("5.jpg", "image/jpeg", JpegBytes)]));
    }

    private ProductImageService CreateService(ECommerceDbContext context) =>
        new(context, _storage, Microsoft.Extensions.Options.Options.Create(Options));

    private static async Task<int> SeedProductAsync(ECommerceDbContext context)
    {
        var product = TestData.Product("Gallery Product", imageUrl: null);
        context.Products.Add(product);
        await context.SaveChangesAsync();
        return product.Id;
    }

    private static FormFile File(string name, string contentType, byte[] bytes) =>
        new(new MemoryStream(bytes), 0, bytes.Length, "files", name)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType,
        };
}
