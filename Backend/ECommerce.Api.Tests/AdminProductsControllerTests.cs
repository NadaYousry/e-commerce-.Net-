using ECommerce.Api.Controllers;
using ECommerce.Api.Data;
using ECommerce.Api.Entities;
using ECommerce.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Tests;

public sealed class AdminProductsControllerTests : SqliteTestBase
{
    private readonly InMemoryFileStorage _storage = new();

    [Fact]
    public async Task GetProducts_IncludesInactiveProducts()
    {
        await using var context = CreateContext();
        context.Products.AddRange(TestData.Product("Active", isActive: true), TestData.Product("Hidden", isActive: false));
        await context.SaveChangesAsync();

        var result = await CreateController(context).GetProducts(new ProductQuery());

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var products = Assert.IsAssignableFrom<IEnumerable<ProductListItemResponse>>(okResult.Value);
        Assert.Equal(2, products.Count());
    }

    [Fact]
    public async Task CreateThenUpdateProduct_PersistsChanges()
    {
        await using var context = CreateContext();
        var controller = CreateController(context);

        var created = await controller.CreateProduct(new ProductUpsertRequest(
            "  Linen Shirt  ", "A breathable linen shirt for warm days.", 950m, 20, Category.GeneralCategoryId));

        var createdResult = Assert.IsType<CreatedAtActionResult>(created.Result);
        var createdProduct = Assert.IsType<ProductDetailsResponse>(createdResult.Value);
        Assert.Equal("Linen Shirt", createdProduct.Name);

        var updated = await controller.UpdateProduct(createdProduct.Id, new ProductUpsertRequest(
            "Linen Shirt", "A breathable linen shirt for warm days.", 800m, 5, Category.GeneralCategoryId, IsActive: false));

        Assert.IsType<OkObjectResult>(updated.Result);
        var stored = await context.Products.AsNoTracking().SingleAsync(product => product.Id == createdProduct.Id);
        Assert.Equal(800m, stored.Price);
        Assert.Equal(800m, stored.FinalPrice);
        Assert.Equal(5, stored.StockQuantity);
        Assert.False(stored.IsActive);
    }

    [Fact]
    public async Task CreateProduct_WithPercentDiscount_StoresBackendCalculatedFinalPrice()
    {
        await using var context = CreateContext();

        var result = await CreateController(context).CreateProduct(new ProductUpsertRequest(
            "Discounted Lamp", "A lamp that is currently on offer.", 199.99m, 4, Category.GeneralCategoryId, DiscountPercent: 15m));

        var product = Assert.IsType<ProductDetailsResponse>(Assert.IsType<CreatedAtActionResult>(result.Result).Value);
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
        var controller = CreateController(context);

        var result = await controller.CreateProduct(new ProductUpsertRequest(
            "Bad Discount", "A product with an invalid discount.", 100m, 1, Category.GeneralCategoryId, percent, amount));

        Assert.IsType<ObjectResult>(result.Result);
        Assert.True(controller.ModelState.ContainsKey(expectedField));
        Assert.False(await context.Products.AnyAsync());
    }

    [Fact]
    public async Task CreateProduct_RejectsUnknownCategory()
    {
        await using var context = CreateContext();
        var controller = CreateController(context);

        var result = await controller.CreateProduct(new ProductUpsertRequest(
            "Orphan", "A product without a real category.", 100m, 1, CategoryId: 999));

        Assert.IsType<ObjectResult>(result.Result);
        Assert.True(controller.ModelState.ContainsKey(nameof(ProductUpsertRequest.CategoryId)));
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

        var result = await CreateController(context).DeleteProduct(product.Id);

        Assert.IsType<NoContentResult>(result);
        Assert.False(await context.Products.AnyAsync());
        Assert.False(await context.ProductImages.AnyAsync());
        Assert.Empty(_storage.Files);
    }

    [Fact]
    public async Task UpdateAndDelete_ReturnNotFound_ForMissingProduct()
    {
        await using var context = CreateContext();
        var controller = CreateController(context);

        var update = await controller.UpdateProduct(999, new ProductUpsertRequest(
            "Missing", "This product does not exist.", 10m, 1, Category.GeneralCategoryId));
        var delete = await controller.DeleteProduct(999);

        Assert.IsType<NotFoundResult>(update.Result);
        Assert.IsType<NotFoundResult>(delete);
    }

    private AdminProductsController CreateController(ECommerceDbContext context) =>
        new(context, new ProductCatalogService(context), _storage);
}
