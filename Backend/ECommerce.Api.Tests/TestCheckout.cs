using ECommerce.Api.Domain;
using ECommerce.Api.Features.Carts;
using ECommerce.Api.Features.Catalog;
using ECommerce.Api.Features.Checkout;
using ECommerce.Api.Features.Delivery;
using ECommerce.Api.Features.Notifications;
using ECommerce.Api.Features.Orders;
using ECommerce.Api.Infrastructure.Email;
using ECommerce.Api.Infrastructure.Payments;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Tests;

/// <summary>What a test wants to buy: the cart lines plus the checkout form.</summary>
public sealed record CartCheckout(
    IReadOnlyList<CheckoutLineRequest> Items,
    CheckoutAddressRequest Address,
    PaymentMethod PaymentMethod,
    CardDetailsRequest? Card = null,
    Guid? CheckoutId = null);

/// <summary>A clock the test can move forward.</summary>
public sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>A gateway whose behaviour each test decides (succeed, decline, throw, run code mid-charge).</summary>
public sealed class ScriptedGateway(Func<PaymentCharge, Task<PaymentGatewayResult>> charge) : IPaymentGateway
{
    public List<PaymentCharge> Charges { get; } = [];

    public Task<PaymentGatewayResult> ChargeAsync(PaymentCharge request, CancellationToken cancellationToken = default)
    {
        Charges.Add(request);
        return charge(request);
    }

    public static ScriptedGateway Succeeding() => new(_ => Task.FromResult(new PaymentGatewayResult(true, null, "ref_ok")));
}

public static class TestCheckout
{
    public static CartService CartService(ECommerceDbContext context) =>
        new(context, new OrderPricingService(context), TimeProvider.System);

    /// <summary>The real email service, writing to the test database's outbox (nothing is ever sent).</summary>
    public static NotificationEmails Emails(ECommerceDbContext context)
    {
        var options = Options.Create(new EmailOptions());
        return new(context, new EmailTemplateRenderer(options, TimeProvider.System), options, TimeProvider.System, NullLogger<NotificationEmails>.Instance);
    }

    public static OrderService OrderService(ECommerceDbContext context) =>
        new(context, new InventoryService(context), Emails(context), TimeProvider.System);

    public static CheckoutService CreateService(ECommerceDbContext context, IPaymentGateway? gateway = null, TimeProvider? time = null) =>
        new(context,
            new OrderPricingService(context),
            gateway ?? new MockPaymentGateway(),
            OrderService(context),
            CartService(context),
            new CountryDeliveryFeeCalculator(context),
            new InventoryService(context),
            Emails(context),
            Options.Create(new PaymentOptions { MockGatewayEnabled = true, PendingAttemptTimeoutMinutes = 10 }),
            time ?? TimeProvider.System,
            NullLogger<CheckoutService>.Instance);

    /// <summary>Checkout reads the customer's cart from the database, so tests fill the cart first.</summary>
    public static async Task<OrderDetailsResponse> PlaceWithCartAsync(
        this CheckoutService service, ECommerceDbContext context, Guid userId, CartCheckout checkout)
    {
        await FillCartAsync(context, userId, checkout.Items);
        return await service.PlaceOrderAsync(userId, new CheckoutRequest(
            checkout.Address, checkout.PaymentMethod, checkout.Card, checkout.CheckoutId ?? Guid.NewGuid()));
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
