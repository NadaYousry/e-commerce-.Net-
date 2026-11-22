using ECommerce.Api.Domain;
using ECommerce.Api.Features.Catalog;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Tests;

public sealed class ProductsControllerTests : SqliteTestBase
{
    [Fact]
    public async Task GetProducts_ReturnsOnlyActiveProducts()
    {
        await using var context = CreateContext();
        context.Products.AddRange(
            TestData.Product("Active Product", price: 150m, stock: 10),
            TestData.Product("Hidden Product", price: 200m, stock: 5, isActive: false));
        await context.SaveChangesAsync();

        var result = await new ProductsController(new ProductCatalogService(context)).GetProducts(new ProductQuery());

        var okResult = Assert.IsType<OkObjectResult>(result.Result);
        var products = Assert.IsAssignableFrom<IEnumerable<ProductListItemResponse>>(okResult.Value).ToList();

        Assert.Single(products);
        Assert.Equal("Active Product", products[0].Name);
        Assert.Equal("https://example.com/product.jpg", products[0].PrimaryImageUrl);
    }

    [Fact]
    public async Task GetProduct_ReturnsNotFound_WhenProductDoesNotExistOrIsInactive()
    {
        await using var context = CreateContext();
        var inactive = TestData.Product("Inactive Product", isActive: false);
        context.Products.Add(inactive);
        await context.SaveChangesAsync();

        var controller = new ProductsController(new ProductCatalogService(context));

        Assert.IsType<NotFoundResult>((await controller.GetProduct(9999)).Result);
        Assert.IsType<NotFoundResult>((await controller.GetProduct(inactive.Id)).Result);
    }
}
