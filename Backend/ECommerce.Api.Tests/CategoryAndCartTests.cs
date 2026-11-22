using System.Text.Json;
using ECommerce.Api.Controllers;
using ECommerce.Api.Entities;
using ECommerce.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Tests;

public sealed class CategoryAndCartTests : SqliteTestBase
{
    [Fact]
    public async Task CreateCategory_RejectsDuplicateNameIgnoringCase()
    {
        await using var context = CreateContext();
        var controller = new AdminCategoriesController(context);
        await controller.CreateCategory(new CategoryUpsertRequest("Lighting", null));

        var result = await controller.CreateCategory(new CategoryUpsertRequest("lighting", "dupe"));

        Assert.IsType<ObjectResult>(result.Result);
        Assert.True(controller.ModelState.ContainsKey(nameof(CategoryUpsertRequest.Name)));
        Assert.Equal(1, await context.Categories.CountAsync(category => category.Name == "Lighting"));
    }

    [Fact]
    public async Task CreateCategory_StoresBlankDescriptionAsNull()
    {
        await using var context = CreateContext();

        var result = await new AdminCategoriesController(context).CreateCategory(new CategoryUpsertRequest("Garden", "   "));

        var created = Assert.IsType<CategoryResponse>(Assert.IsType<CreatedResult>(result.Result).Value);
        Assert.Null(created.Description);
    }

    [Fact]
    public async Task DeleteCategory_ReturnsConflict_WhenProductsStillUseIt()
    {
        await using var context = CreateContext();
        context.Products.Add(TestData.Product("Uses General"));
        await context.SaveChangesAsync();

        var result = await new AdminCategoriesController(context).DeleteCategory(Category.GeneralCategoryId);

        Assert.Equal(StatusCodes.Status409Conflict, Assert.IsType<ObjectResult>(result).StatusCode);
        Assert.True(await context.Categories.AnyAsync(category => category.Id == Category.GeneralCategoryId));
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

        var quote = await new OrderPricingService(context, TestData.Delivery()).QuoteAsync(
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
        Assert.Equal(75m, quote.DeliveryFee);   // 300 is under the 3000 free-delivery threshold
        Assert.Equal(375m, quote.Total);
    }

    [Fact]
    public void JsonTrimming_TrimsStrings_KeepsNulls_AndLeavesPasswordsUntouched()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new TrimmingStringConverter());

        var address = JsonSerializer.Deserialize<CheckoutAddressRequest>(
            """{"fullName":"  Nada  ","phoneNumber":" +20100 ","country":"Egypt","city":" Cairo","streetAddress":"Street ","buildingApartmentDetails":null}""",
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
