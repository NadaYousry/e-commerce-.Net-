using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Checkout;
using ECommerce.Api.Features.Orders;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Tests;

public sealed class OrderServiceTests : SqliteTestBase
{
    private static readonly CheckoutAddressRequest Address = new("Order User", "+201000000000", "EG", "Cairo", "Street 1", null);
    private static readonly Guid AdminId = Guid.NewGuid();

    [Fact]
    public async Task Admin_MovesOrderAlongDeliveryPath_AndCashIsSettledOnDelivery()
    {
        await using var context = CreateContext();
        var (_, orderId, _) = await PlaceCodOrderAsync(context);
        var service = TestCheckout.OrderService(context);

        foreach (var status in new[] { OrderStatus.Preparing, OrderStatus.Shipped, OrderStatus.OutForDelivery, OrderStatus.Delivered })
        {
            await service.UpdateStatusByAdminAsync(AdminId, orderId, status);
        }

        var order = await service.GetForAdminAsync(orderId);
        Assert.Equal(OrderStatus.Delivered, order.OrderStatus);
        Assert.Equal(PaymentStatus.Succeeded, order.PaymentStatus);
        Assert.Equal(OrderStatusRules.DeliveryPath, order.StatusHistory.Select(h => h.Status));
        Assert.Empty(order.NextStatuses);
    }

    [Theory]
    [InlineData(OrderStatus.Shipped)]     // skipping Preparing
    [InlineData(OrderStatus.Delivered)]
    [InlineData(OrderStatus.Pending)]     // going backwards
    public async Task Admin_CannotMakeInvalidTransitions(OrderStatus target)
    {
        await using var context = CreateContext();
        var (_, orderId, _) = await PlaceCodOrderAsync(context);

        await Assert.ThrowsAsync<BusinessRuleException>(() => TestCheckout.OrderService(context).UpdateStatusByAdminAsync(AdminId, orderId, target));
    }

    [Fact]
    public async Task Admin_CannotConfirmUnpaidCardOrder_ByHand()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, stock: 5);
        var checkout = CreateCheckout(context);
        var placed = await checkout.PlaceWithCartAsync(context, user.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 1)], Address, PaymentMethod.MockCard,
            new CardDetailsRequest { Number = "4000000000000002", ExpiryMonth = 1, ExpiryYear = DateTime.UtcNow.Year + 1, Cvc = "123", HolderName = "X Y" }));

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => TestCheckout.OrderService(context).UpdateStatusByAdminAsync(AdminId, placed.Id, OrderStatus.Confirmed));
        Assert.Contains("automatically", error.Message);
    }

    [Fact]
    public async Task CancellingConfirmedOrder_ReturnsStock_AndRefundsCardPayment()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, stock: 5);
        var placed = await CreateCheckout(context).PlaceWithCartAsync(context, user.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 2)], Address, PaymentMethod.MockCard,
            new CardDetailsRequest { Number = "4242424242424242", ExpiryMonth = 1, ExpiryYear = DateTime.UtcNow.Year + 1, Cvc = "123", HolderName = "X Y" }));
        Assert.Equal(3, await CheckoutServiceTests.StockOf(context, product.Id));

        var cancelled = await TestCheckout.OrderService(context).CancelByCustomerAsync(user.Id, placed.Id);

        Assert.Equal(OrderStatus.Cancelled, cancelled.OrderStatus);
        Assert.Equal(PaymentStatus.Refunded, cancelled.PaymentStatus);
        Assert.Equal(5, await CheckoutServiceTests.StockOf(context, product.Id));
    }

    [Fact]
    public async Task CancellingPendingOrder_DoesNotAddStockThatWasNeverTaken()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, stock: 5);
        var placed = await CreateCheckout(context).PlaceWithCartAsync(context, user.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 2)], Address, PaymentMethod.MockCard,
            new CardDetailsRequest { Number = "4000000000000002", ExpiryMonth = 1, ExpiryYear = DateTime.UtcNow.Year + 1, Cvc = "123", HolderName = "X Y" }));

        await TestCheckout.OrderService(context).CancelByCustomerAsync(user.Id, placed.Id);

        Assert.Equal(5, await CheckoutServiceTests.StockOf(context, product.Id));
    }

    [Fact]
    public async Task Customer_CannotCancelShippedOrder()
    {
        await using var context = CreateContext();
        var (userId, orderId, _) = await PlaceCodOrderAsync(context);
        var service = TestCheckout.OrderService(context);
        await service.UpdateStatusByAdminAsync(AdminId, orderId, OrderStatus.Preparing);
        await service.UpdateStatusByAdminAsync(AdminId, orderId, OrderStatus.Shipped);

        await Assert.ThrowsAsync<BusinessRuleException>(() => service.CancelByCustomerAsync(userId, orderId));
    }

    [Fact]
    public async Task Customers_OnlySeeTheirOwnOrders()
    {
        await using var context = CreateContext();
        var (ownerId, orderId, _) = await PlaceCodOrderAsync(context);
        var stranger = TestData.User("stranger@example.com");
        context.Users.Add(stranger);
        await context.SaveChangesAsync();
        var service = TestCheckout.OrderService(context);

        Assert.Single(await service.ListForCustomerAsync(ownerId));
        Assert.Empty(await service.ListForCustomerAsync(stranger.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetForCustomerAsync(stranger.Id, orderId));
        await Assert.ThrowsAsync<NotFoundException>(() => service.CancelByCustomerAsync(stranger.Id, orderId));
    }

    [Fact]
    public async Task AdminList_FiltersByStatusAndSearch()
    {
        await using var context = CreateContext();
        var (_, orderId, _) = await PlaceCodOrderAsync(context);
        var service = TestCheckout.OrderService(context);

        Assert.Single(await service.ListForAdminAsync(OrderStatus.Confirmed, null));
        Assert.Empty(await service.ListForAdminAsync(OrderStatus.Delivered, null));
        Assert.Single(await service.ListForAdminAsync(null, $"#{orderId}"));
        Assert.Single(await service.ListForAdminAsync(null, "order user"));
    }

    private static CheckoutService CreateCheckout(ECommerceDbContext context) => TestCheckout.CreateService(context);

    private static async Task<(Guid UserId, int OrderId, int ProductId)> PlaceCodOrderAsync(ECommerceDbContext context)
    {
        var (user, product) = await SeedAsync(context, stock: 5);
        var order = await CreateCheckout(context).PlaceWithCartAsync(context, user.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 1)], Address, PaymentMethod.CashOnDelivery));
        return (user.Id, order.Id, product.Id);
    }

    private static async Task<(ApplicationUser User, Product Product)> SeedAsync(ECommerceDbContext context, int stock)
    {
        var user = TestData.User($"{Guid.NewGuid():N}@example.com");
        user.DisplayName = "Order User";
        var product = TestData.Product($"Product {Guid.NewGuid():N}", price: 500m, stock: stock);
        context.Users.Add(user);
        context.Products.Add(product);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        return (user, product);
    }
}
