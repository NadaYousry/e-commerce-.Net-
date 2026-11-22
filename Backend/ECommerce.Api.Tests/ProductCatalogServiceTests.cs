using ECommerce.Api.Domain;
using ECommerce.Api.Features.Catalog;
using ECommerce.Api.Infrastructure.Persistence;

namespace ECommerce.Api.Tests;

public sealed class ProductCatalogServiceTests : SqliteTestBase
{
    [Fact]
    public async Task Search_MatchesNameCaseInsensitively_AndTrimsInput()
    {
        await using var context = await SeedAsync();

        var results = await new ProductCatalogService(context).SearchAsync(new ProductQuery { Search = "  LAMP " }, includeInactive: false);

        Assert.Equal(["Desk Lamp", "Floor Lamp"], results.Select(p => p.Name).Order());
    }

    [Fact]
    public async Task Search_TreatsPercentSignLiterally()
    {
        await using var context = await SeedAsync();

        var results = await new ProductCatalogService(context).SearchAsync(new ProductQuery { Search = "%" }, includeInactive: false);

        Assert.Equal("100% Cotton Tee", Assert.Single(results).Name);
    }

    [Fact]
    public async Task Filters_CombineCategoryPriceStockAndOffers()
    {
        await using var context = await SeedAsync(out var lightingId);

        var results = await new ProductCatalogService(context).SearchAsync(new ProductQuery
        {
            CategoryId = lightingId,
            MinPrice = 100m,
            MaxPrice = 900m,
            InStock = true,
            OnSale = true,
        }, includeInactive: false);

        // Floor Lamp: 1000 -> 800 after 20% off, in stock, on sale. Desk Lamp is 300 but not on sale.
        Assert.Equal("Floor Lamp", Assert.Single(results).Name);
    }

    [Fact]
    public async Task Sort_ByPrice_UsesDiscountedPriceAndNumericOrder()
    {
        await using var context = await SeedAsync();
        var service = new ProductCatalogService(context);

        var ascending = await service.SearchAsync(new ProductQuery { Sort = ProductSort.PriceAsc }, includeInactive: false);
        var descending = await service.SearchAsync(new ProductQuery { Sort = ProductSort.PriceDesc }, includeInactive: false);

        // 9.50 < 80 < 300 < 800 (Floor Lamp's discounted price) proves numeric, not text, ordering.
        Assert.Equal(["Sticker", "100% Cotton Tee", "Desk Lamp", "Floor Lamp"], ascending.Select(p => p.Name));
        Assert.Equal(ascending.Select(p => p.Name).Reverse(), descending.Select(p => p.Name));
    }

    [Fact]
    public async Task Search_ExcludesInactiveProducts_UnlessAdminListing()
    {
        await using var context = await SeedAsync();
        var service = new ProductCatalogService(context);

        Assert.DoesNotContain(await service.SearchAsync(new ProductQuery(), includeInactive: false), p => p.Name == "Retired");
        Assert.Contains(await service.SearchAsync(new ProductQuery(), includeInactive: true), p => p.Name == "Retired");
    }

    private Task<ECommerceDbContext> SeedAsync() => SeedAsync(out _);

    private Task<ECommerceDbContext> SeedAsync(out int lightingId)
    {
        var context = CreateContext();
        var lighting = new Category { Name = "Lighting" };
        context.Categories.Add(lighting);
        context.SaveChanges();
        lightingId = lighting.Id;

        context.Products.AddRange(
            TestData.Product("Desk Lamp", price: 300m, stock: 4, categoryId: lighting.Id),
            TestData.Product("Floor Lamp", price: 1000m, stock: 2, categoryId: lighting.Id, discountPercent: 20m),
            TestData.Product("100% Cotton Tee", price: 80m, stock: 10),
            TestData.Product("Sticker", price: 9.50m, stock: 0),
            TestData.Product("Retired", price: 50m, isActive: false));
        context.SaveChanges();
        return Task.FromResult(context);
    }
}
