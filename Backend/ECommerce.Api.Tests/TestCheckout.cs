using ECommerce.Api.Data;
using ECommerce.Api.Domain;
using ECommerce.Api.Entities;
using ECommerce.Api.Features.Carts;
using ECommerce.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Tests;

/// <summary>What a test wants to buy: the cart lines plus the checkout form.</summary>
public sealed record CartCheckout(
    IReadOnlyList<CheckoutLineRequest> Items,
    CheckoutAddressRequest Address,
    PaymentMethod PaymentMethod,
    CardDetailsRequest? Card = null);

public static class TestCheckout
{
    public static CartService CartService(ECommerceDbContext context) =>
        new(context, new OrderPricingService(context, TestData.Delivery()), TimeProvider.System);

    public static CheckoutService CreateService(ECommerceDbContext context) =>
        new(context,
            new OrderPricingService(context, TestData.Delivery()),
            new MockPaymentGateway(),
            new OrderService(context),
            CartService(context),
            Options.Create(new PaymentOptions { MockGatewayEnabled = true }));

    /// <summary>Checkout reads the customer's cart from the database, so tests fill the cart first.</summary>
    public static async Task<OrderDetailsResponse> PlaceWithCartAsync(
        this CheckoutService service, ECommerceDbContext context, Guid userId, CartCheckout checkout)
    {
        await FillCartAsync(context, userId, checkout.Items);
        return await service.PlaceOrderAsync(userId, new CheckoutRequest(checkout.Address, checkout.PaymentMethod, checkout.Card));
    }

    public static async Task FillCartAsync(ECommerceDbContext context, Guid userId, IEnumerable<CheckoutLineRequest> items)
    {
        var now = DateTimeOffset.UtcNow;
        var cart = await context.Carts.Include(c => c.Items).SingleOrDefaultAsync(c => c.UserId == userId);
        if (cart is null)
        {
            cart = new Cart { UserId = userId, CreatedAtUtc = now, UpdatedAtUtc = now };
            context.Carts.Add(cart);
        }

        cart.Items.Clear();
        foreach (var item in items)
        {
            cart.Items.Add(new CartItem { ProductId = item.ProductId, Quantity = item.Quantity, AddedAtUtc = now });
        }

        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
    }
}
