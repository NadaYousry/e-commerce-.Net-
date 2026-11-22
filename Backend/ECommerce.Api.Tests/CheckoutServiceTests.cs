using ECommerce.Api.Data;
using ECommerce.Api.Entities;
using ECommerce.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Tests;

public sealed class CheckoutServiceTests : SqliteTestBase
{
    private static readonly CheckoutAddressRequest Address =
        new("Checkout User", "+201000000000", "Egypt", "Cairo", "Main Street", "Apartment 7");

    [Fact]
    public async Task CheckoutAsync_WhenMockCardSucceeds_ConfirmsOrderAndReducesStock()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Demo Product", price: 200m, stock: 5));

        var result = await CreateService(context).CheckoutAsync(user.Id, new CheckoutRequest(
            [new CheckoutLineRequest(product.Id, 2)], Address, PaymentMethod.MockCard, true));

        Assert.Equal(OrderStatus.Confirmed, result.OrderStatus);
        Assert.Equal(PaymentStatus.Succeeded, result.PaymentStatus);
        Assert.Equal(400m, result.Subtotal);
        Assert.Equal(3, await StockOf(context, product.Id));
    }

    [Fact]
    public async Task CheckoutAsync_WhenMockCardDeclines_KeepsStock()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Declined Product", price: 150m, stock: 4));

        var result = await CreateService(context).CheckoutAsync(user.Id, new CheckoutRequest(
            [new CheckoutLineRequest(product.Id, 1)], Address, PaymentMethod.MockCard, false));

        Assert.Equal(PaymentStatus.Failed, result.PaymentStatus);
        Assert.Equal(4, await StockOf(context, product.Id));
    }

    [Fact]
    public async Task CheckoutAsync_UsesDiscountedPriceFromDatabase()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Sale Item", price: 1000m, stock: 5, discountPercent: 25m));

        var result = await CreateService(context).CheckoutAsync(user.Id, new CheckoutRequest(
            [new CheckoutLineRequest(product.Id, 2)], Address, PaymentMethod.CashOnDelivery));

        Assert.Equal(750m, Assert.Single(result.Items).UnitPrice);
        Assert.Equal(1500m, result.Subtotal);
    }

    [Fact]
    public async Task CheckoutAsync_RejectsOutOfStockProduct_AndCreatesNoOrder()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Sold Out", stock: 0));

        await Assert.ThrowsAsync<BusinessRuleException>(() => CreateService(context).CheckoutAsync(user.Id, new CheckoutRequest(
            [new CheckoutLineRequest(product.Id, 1)], Address, PaymentMethod.CashOnDelivery)));

        Assert.False(await context.Orders.AnyAsync());
        Assert.Equal(0, await StockOf(context, product.Id));
    }

    [Fact]
    public async Task CheckoutAsync_StoresBlankOptionalAddressLineAsNull()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Plain", stock: 2));

        var result = await CreateService(context).CheckoutAsync(user.Id, new CheckoutRequest(
            [new CheckoutLineRequest(product.Id, 1)], Address with { BuildingApartmentDetails = "   " }, PaymentMethod.CashOnDelivery));

        Assert.Null(result.BuildingApartmentDetails);
    }

    private static CheckoutService CreateService(ECommerceDbContext context) =>
        new(context, new OrderPricingService(context));

    private static async Task<(ApplicationUser User, Product Product)> SeedAsync(ECommerceDbContext context, Product product)
    {
        var user = TestData.User($"{Guid.NewGuid():N}@example.com");
        context.Users.Add(user);
        context.Products.Add(product);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        return (user, product);
    }

    private static Task<int> StockOf(ECommerceDbContext context, int productId) =>
        context.Products.AsNoTracking().Where(p => p.Id == productId).Select(p => p.StockQuantity).SingleAsync();
}
