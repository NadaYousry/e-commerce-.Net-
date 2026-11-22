using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Catalog;
using ECommerce.Api.Features.ProductImages;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Tests;

public sealed class ProductAdminServiceTests : SqliteTestBase
{
    private readonly InMemoryFileStorage _storage = new();

    [Fact]
    public async Task CreateThenUpdateProduct_PersistsChanges()
    {
        await using var context = CreateContext();
        var service = CreateService(context);

        var created = await service.CreateAsync(Guid.NewGuid(), new ProductUpsertRequest(
            "  Linen Shirt  ", "A breathable linen shirt for warm days.", 950m, 20, Category.GeneralCategoryId));
        Assert.Equal("Linen Shirt", created.Name);

        await service.UpdateAsync(created.Id, new ProductUpsertRequest(
            "Linen Shirt", "A breathable linen shirt for warm days.", 800m, 5, Category.GeneralCategoryId, IsActive: false));

        var stored = await context.Products.AsNoTracking().SingleAsync(product => product.Id == created.Id);
        Assert.Equal(800m, stored.Price);
        Assert.Equal(800m, stored.FinalPrice);
        Assert.Equal(5, stored.StockQuantity);
        Assert.False(stored.IsActive);
    }

    [Fact]
    public async Task CreateProduct_WithPercentDiscount_StoresBackendCalculatedFinalPrice()
    {
        await using var context = CreateContext();

        var product = await CreateService(context).CreateAsync(Guid.NewGuid(), new ProductUpsertRequest(
            "Discounted Lamp", "A lamp that is currently on offer.", 199.99m, 4, Category.GeneralCategoryId, DiscountPercent: 15m));

        Assert.Equal(169.99m, product.FinalPrice); // 199.99 * 0.85 = 169.9915 -> 169.99
        Assert.True(product.IsOnSale);
    }

    [Theory]
    [InlineData(10, 5, "DiscountAmount")]      // both discount types at once
    [InlineData(95, null, "DiscountPercent")]  // percent above the 90% cap
    [InlineData(null, 100, "DiscountAmount")]  // amount equal to the price
    public async Task CreateProduct_RejectsInvalidDiscounts(int? percent, int? amount, string expectedField)
    {
        await using var context = CreateContext();

        var error = await Assert.ThrowsAsync<RequestValidationException>(() => CreateService(context).CreateAsync(Guid.NewGuid(), new ProductUpsertRequest(
            "Bad Discount", "A product with an invalid discount.", 100m, 1, Category.GeneralCategoryId, percent, amount)));

        Assert.True(error.Errors.ContainsKey(expectedField));
        Assert.False(await context.Products.AnyAsync());
    }

    [Fact]
    public async Task CreateProduct_RejectsUnknownCategory()
    {
        await using var context = CreateContext();

        var error = await Assert.ThrowsAsync<RequestValidationException>(() => CreateService(context).CreateAsync(Guid.NewGuid(), new ProductUpsertRequest(
            "Orphan", "A product without a real category.", 100m, 1, CategoryId: 999)));

        Assert.True(error.Errors.ContainsKey(nameof(ProductUpsertRequest.CategoryId)));
    }

    [Fact]
    public async Task DeleteProduct_RemovesProductImagesAndStoredFiles()
    {
        await using var context = CreateContext();
        var product = TestData.Product("Disposable", imageUrl: null);
        var key = await _storage.SaveAsync(new MemoryStream([1, 2, 3]), "products", ".jpg");
        product.Images.Add(new ProductImage { Url = _storage.GetPublicUrl(key), StorageKey = key, IsPrimary = true });
        context.Products.Add(product);
        await context.SaveChangesAsync();

        await CreateService(context).DeleteAsync(product.Id);

        Assert.False(await context.Products.AnyAsync());
        Assert.False(await context.ProductImages.AnyAsync());
        Assert.Empty(_storage.Files);
    }

    [Fact]
    public async Task UpdateAndDelete_ThrowNotFound_ForMissingProduct()
    {
        await using var context = CreateContext();
        var service = CreateService(context);

        await Assert.ThrowsAsync<NotFoundException>(() => service.UpdateAsync(999, new ProductUpsertRequest(
            "Missing", "This product does not exist.", 10m, 1, Category.GeneralCategoryId)));
        await Assert.ThrowsAsync<NotFoundException>(() => service.DeleteAsync(999));
    }

    private ProductAdminService CreateService(ECommerceDbContext context)
    {
        var images = new ProductImageService(context, _storage, Options.Create(new ImageUploadOptions()), TimeProvider.System, NullLogger<ProductImageService>.Instance);
        return new ProductAdminService(context, new ProductCatalogService(context), images, _storage, NullLogger<ProductAdminService>.Instance);
    }
}

/// <summary>The upload workflow over real HTTP, with files on (temporary) disk.</summary>
public sealed class ProductUploadApiTests : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly ApiFactory _factory = new();

    [Fact]
    public async Task Admin_UploadsFirst_ThenCreatesTheProduct_AndOnlyTheFinalImageIsPublic()
    {
        await _factory.CreateUserAsync("curator@example.com", AppRoles.Admin);
        var admin = await _factory.SignInAsync("curator@example.com");
        var anonymous = _factory.CreateClient();

        var uploads = await UploadAsync(admin, ("front.jpg", "image/jpeg", ProductImageTests.JpegBytes), ("back.png", "image/png", ProductImageTests.PngBytes));
        var tempKey = await _factory.WithDbAsync(db => db.TemporaryUploads.Select(u => u.StorageKey).FirstAsync());
        // Temporary files are not served to anyone.
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/uploads/{tempKey}")).StatusCode);

        var created = await admin.PostAsJsonAsync("/api/admin/products", new
        {
            name = "Ceramic Vase",
            description = "A hand-glazed ceramic vase.",
            price = 400,
            stockQuantity = 3,
            categoryId = Category.GeneralCategoryId,
            images = new[] { new { uploadId = uploads[0].Id, isPrimary = false }, new { uploadId = uploads[1].Id, isPrimary = true } },
        });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var product = (await created.Content.ReadFromJsonAsync<ProductDetailsResponse>(Json))!;
        var main = Assert.Single(product.Images, image => image.IsPrimary);
        Assert.EndsWith(".png", main.Url);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync(main.Url)).StatusCode); // the product image is public
        Assert.False(await _factory.WithDbAsync(db => db.TemporaryUploads.AnyAsync()));
    }

    [Fact]
    public async Task InvalidFiles_AreRejected()
    {
        await _factory.CreateUserAsync("curator2@example.com", AppRoles.Admin);
        var admin = await _factory.SignInAsync("curator2@example.com");

        var response = await admin.PostAsync("/api/admin/uploads/images", Form(("notes.jpg", "image/jpeg", "not really an image"u8.ToArray())));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(await _factory.WithDbAsync(db => db.TemporaryUploads.AnyAsync()));
    }

    [Fact]
    public async Task OnlyAdmins_CanUpload()
    {
        await _factory.CreateUserAsync("shopper@example.com", AppRoles.Customer);
        var customer = await _factory.SignInAsync("shopper@example.com");
        var body = Form(("a.jpg", "image/jpeg", ProductImageTests.JpegBytes));

        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().PostAsync("/api/admin/uploads/images", body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PostAsync("/api/admin/uploads/images", Form(("a.jpg", "image/jpeg", ProductImageTests.JpegBytes)))).StatusCode);
    }

    private static async Task<List<TemporaryUploadResponse>> UploadAsync(HttpClient client, params (string Name, string Type, byte[] Bytes)[] files)
    {
        var response = await client.PostAsync("/api/admin/uploads/images", Form(files));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<List<TemporaryUploadResponse>>(Json))!;
    }

    private static MultipartFormDataContent Form(params (string Name, string Type, byte[] Bytes)[] files)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, type, bytes) in files)
        {
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue(type);
            form.Add(content, "files", name);
        }

        return form;
    }

    public void Dispose() => _factory.Dispose();
}
