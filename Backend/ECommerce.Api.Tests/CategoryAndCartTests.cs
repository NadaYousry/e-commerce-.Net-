using System.Text.Json;
using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Auth;
using ECommerce.Api.Features.Catalog;
using ECommerce.Api.Features.Checkout;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Tests;

public sealed class CategoryAndCartTests : SqliteTestBase
{
    [Fact]
    public async Task CreateCategory_RejectsDuplicateNameIgnoringCase()
    {
        await using var context = CreateContext();
        var service = new CategoryService(context);
        await service.CreateAsync(new CategoryUpsertRequest("Lighting", null));

        var error = await Assert.ThrowsAsync<RequestValidationException>(() => service.CreateAsync(new CategoryUpsertRequest("lighting", "dupe")));

        Assert.True(error.Errors.ContainsKey(nameof(CategoryUpsertRequest.Name)));
        Assert.Equal(1, await context.Categories.CountAsync(category => category.Name == "Lighting"));
    }

    [Fact]
    public async Task CreateCategory_StoresBlankDescriptionAsNull()
    {
        await using var context = CreateContext();

        var created = await new CategoryService(context).CreateAsync(new CategoryUpsertRequest("Garden", "   "));

        Assert.Null(created.Description);
    }

    [Fact]
    public async Task DeleteCategory_IsRefused_WhenProductsStillUseIt()
    {
        await using var context = CreateContext();
        context.Products.Add(TestData.Product("Uses General"));
        await context.SaveChangesAsync();

        await Assert.ThrowsAsync<BusinessRuleException>(() => new CategoryService(context).DeleteAsync(Category.GeneralCategoryId));

        Assert.True(await context.Categories.AnyAsync(category => category.Id == Category.GeneralCategoryId));
    }

    [Fact]
    public async Task StorefrontCategoryCounts_IgnoreHiddenProducts()
    {
        await using var context = CreateContext();
        context.Products.AddRange(TestData.Product("Visible"), TestData.Product("Hidden", isActive: false));
        await context.SaveChangesAsync();
        var service = new CategoryService(context);

        Assert.Equal(1, (await service.ListAsync(storefront: true)).Single().ProductCount);
        Assert.Equal(2, (await service.ListAsync(storefront: false)).Single().ProductCount);
    }

    [Fact]
    public async Task Quote_FlagsUnavailableLines_AndTotalsOnlyValidOnes()
    {
        await using var context = CreateContext();
        var sale = TestData.Product("Sale", price: 200m, stock: 5, discountAmount: 50m);
        var soldOut = TestData.Product("Sold Out", stock: 0);
        var scarce = TestData.Product("Scarce", stock: 1);
        var hidden = TestData.Product("Hidden", isActive: false);
        context.Products.AddRange(sale, soldOut, scarce, hidden);
        await context.SaveChangesAsync();

        var quote = await new OrderPricingService(context).QuoteAsync(
        [
            new CheckoutLineRequest(sale.Id, 2),
            new CheckoutLineRequest(soldOut.Id, 1),
            new CheckoutLineRequest(scarce.Id, 3),
            new CheckoutLineRequest(hidden.Id, 1),
            new CheckoutLineRequest(9999, 1),
        ]);

        Assert.True(quote.HasIssues);
        Assert.Equal(CartLineIssues.OutOfStock, quote.Lines.Single(l => l.ProductId == soldOut.Id).Issue);
        Assert.Equal(CartLineIssues.InsufficientStock, quote.Lines.Single(l => l.ProductId == scarce.Id).Issue);
        Assert.Equal(CartLineIssues.Unavailable, quote.Lines.Single(l => l.ProductId == hidden.Id).Issue);
        Assert.Equal(CartLineIssues.Unavailable, quote.Lines.Single(l => l.ProductId == 9999).Issue);
        Assert.Equal(400m, quote.Subtotal);
        Assert.Equal(100m, quote.DiscountTotal);
        Assert.Equal(300m, quote.Total);        // products only: delivery is added at checkout per country
    }

    [Fact]
    public void JsonTrimming_TrimsStrings_KeepsNulls_AndLeavesPasswordsUntouched()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new TrimmingStringConverter());

        var address = JsonSerializer.Deserialize<CheckoutAddressRequest>(
            """{"fullName":"  Nada  ","phoneNumber":" +20100 ","countryCode":"EG","city":" Cairo","streetAddress":"Street ","buildingApartmentDetails":null}""",
            options)!;
        var register = JsonSerializer.Deserialize<RegisterRequest>(
            """{"displayName":"  Nada ","email":" nada@example.com ","password":"  Secret#1  "}""",
            options)!;

        Assert.Equal("Nada", address.FullName);
        Assert.Equal("+20100", address.PhoneNumber);
        Assert.Equal("Cairo", address.City);
        Assert.Null(address.BuildingApartmentDetails);
        Assert.Equal("Nada", register.DisplayName);
        Assert.Equal("nada@example.com", register.Email);
        Assert.Equal("  Secret#1  ", register.Password);
    }
}
