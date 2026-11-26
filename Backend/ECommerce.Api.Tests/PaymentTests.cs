using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Checkout;
using ECommerce.Api.Features.Orders;
using ECommerce.Api.Infrastructure.Payments;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Tests;

/// <summary>Payment success, failure, retries and duplicate protection.</summary>
public sealed class PaymentTests : SqliteTestBase
{
    private static readonly CheckoutAddressRequest Address = new("Pay User", "+201000000000", "EG", "Cairo", "Main Street", null);

    private static CardDetailsRequest Card(string number = "4242 4242 4242 4242") =>
        new() { Number = number, ExpiryMonth = 12, ExpiryYear = DateTime.UtcNow.Year + 2, Cvc = "123", HolderName = "Pay User" };

    [Fact]
    public async Task SuccessfulPayment_PersistsSucceeded_ConfirmsOrder_AndTakesStockOnce()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, stock: 5);

        var order = await TestCheckout.CreateService(context).PlaceWithCartAsync(context, user.Id,
            new CartCheckout([new CheckoutLineRequest(product.Id, 2)], Address, PaymentMethod.MockCard, Card()));

        var stored = await context.Orders.AsNoTracking().SingleAsync(o => o.Id == order.Id);
        Assert.Equal(PaymentStatus.Succeeded, stored.PaymentStatus);
        Assert.Equal(OrderStatus.Confirmed, stored.OrderStatus);
        Assert.Equal(PaymentStatus.Succeeded, Assert.Single(order.Payments).PaymentStatus);
        Assert.Equal(3, await StockOf(context, product.Id));
    }

    [Fact]
    public async Task FailedPayment_PersistsFailedWithReason_AndLeavesOrderUnpaidAndStockUntouched()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, stock: 5);

        var order = await TestCheckout.CreateService(context).PlaceWithCartAsync(context, user.Id,
            new CartCheckout([new CheckoutLineRequest(product.Id, 2)], Address, PaymentMethod.MockCard, Card("4000 0000 0000 0002")));

        var stored = await context.Orders.AsNoTracking().Include(o => o.Payments).SingleAsync(o => o.Id == order.Id);
        Assert.Equal(PaymentStatus.Failed, stored.PaymentStatus);
        Assert.Equal(OrderStatus.Pending, stored.OrderStatus);           // not paid, not confirmed
        Assert.Equal("Your card was declined by the bank.", Assert.Single(stored.Payments).FailureReason);
        Assert.Equal(5, await StockOf(context, product.Id));             // nothing deducted
        Assert.True(order.CanPay);                                        // can be retried
        Assert.Empty(await context.CartItems.ToListAsync());              // the cart became the order
    }

    [Fact]
    public async Task SameCheckoutId_ReturnsTheSameOrder_WithoutASecondOrderOrCharge()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, stock: 5);
        var gateway = ScriptedGateway.Succeeding();
        var service = TestCheckout.CreateService(context, gateway);
        var checkoutId = Guid.NewGuid();
        var checkout = new CartCheckout([new CheckoutLineRequest(product.Id, 1)], Address, PaymentMethod.MockCard, Card(), checkoutId);

        var first = await service.PlaceWithCartAsync(context, user.Id, checkout);
        var second = await service.PlaceWithCartAsync(context, user.Id, checkout); // e.g. a double click

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, await context.Orders.CountAsync());
        Assert.Single(gateway.Charges);
        Assert.Equal(4, await StockOf(context, product.Id));
    }

    [Fact]
    public async Task RetryWhileAnotherAttemptIsInProgress_IsRefused_AndNothingIsCharged()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, stock: 5);
        var gateway = new ScriptedGateway(_ => Task.FromResult(new PaymentGatewayResult(false, "Declined.", null)));
        var service = TestCheckout.CreateService(context, gateway);
        var order = await service.PlaceWithCartAsync(context, user.Id,
            new CartCheckout([new CheckoutLineRequest(product.Id, 1)], Address, PaymentMethod.MockCard, Card()));
        // Simulate a payment that another request has just started.
        context.Payments.Add(new Payment { OrderId = order.Id, PaymentMethod = PaymentMethod.MockCard, PaymentStatus = PaymentStatus.Pending, Amount = order.Total, CreatedAtUtc = DateTimeOffset.UtcNow });
        await context.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => service.PayAsync(user.Id, order.Id, Card()));

        Assert.Contains("already being processed", error.Message);
        Assert.Single(gateway.Charges); // only the original attempt reached the gateway
        // While an attempt is in progress the order page hides the "Pay" form.
        Assert.False((await TestCheckout.OrderService(context).GetForCustomerAsync(user.Id, order.Id)).CanPay);
    }

    [Fact]
    public async Task AttemptLeftPendingByACrash_TimesOut_AndTheCustomerCanPayAgain()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, stock: 5);
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var service = TestCheckout.CreateService(context, time: clock);
        var order = await service.PlaceWithCartAsync(context, user.Id,
            new CartCheckout([new CheckoutLineRequest(product.Id, 1)], Address, PaymentMethod.MockCard, Card("4000 0000 0000 0002")));
        context.Payments.Add(new Payment { OrderId = order.Id, PaymentMethod = PaymentMethod.MockCard, PaymentStatus = PaymentStatus.Pending, Amount = order.Total, CreatedAtUtc = clock.Now });
        await context.SaveChangesAsync();
        clock.Now = clock.Now.AddMinutes(11);

        var paid = await service.PayAsync(user.Id, order.Id, Card());

        Assert.Equal(PaymentStatus.Succeeded, paid.PaymentStatus);
        Assert.Contains(paid.Payments, p => p.PaymentStatus == PaymentStatus.Failed && p.FailureReason!.Contains("timed out"));
        Assert.Equal(4, await StockOf(context, product.Id));
    }

    [Fact]
    public async Task GatewayError_IsRecordedAsAFailedPayment_NotAServerError()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, stock: 5);
        var gateway = new ScriptedGateway(_ => throw new HttpRequestException("timeout"));

        var order = await TestCheckout.CreateService(context, gateway).PlaceWithCartAsync(context, user.Id,
            new CartCheckout([new CheckoutLineRequest(product.Id, 1)], Address, PaymentMethod.MockCard, Card()));

        Assert.Equal(PaymentStatus.Failed, order.PaymentStatus);
        Assert.Contains("couldn't reach the payment provider", order.Payments[0].FailureReason);
        Assert.True(order.CanPay);
        Assert.Equal(5, await StockOf(context, product.Id));
    }

    [Fact]
    public async Task StockSoldOutDuringTheCharge_RefundsThePayment_AndTakesNoStock()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, stock: 5);
        var other = TestData.Product("Other", stock: 1);
        context.Products.Add(other);
        await context.SaveChangesAsync();
        // While the gateway is charging, someone else buys the last unit of "Other".
        var gateway = new ScriptedGateway(async _ =>
        {
            await context.Products.Where(p => p.Id == other.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.StockQuantity, 0));
            return new PaymentGatewayResult(true, null, "ref_ok");
        });

        var order = await TestCheckout.CreateService(context, gateway).PlaceWithCartAsync(context, user.Id,
            new CartCheckout([new CheckoutLineRequest(product.Id, 2), new CheckoutLineRequest(other.Id, 1)], Address, PaymentMethod.MockCard, Card()));

        Assert.Equal(OrderStatus.Pending, order.OrderStatus);
        Assert.Equal(PaymentStatus.Failed, order.PaymentStatus);
        Assert.Equal(PaymentStatus.Refunded, order.Payments[0].PaymentStatus);
        Assert.Contains("sold out while your payment was processed", order.Payments[0].FailureReason);
        Assert.Equal(5, await StockOf(context, product.Id)); // the first item's deduction was rolled back
    }

    [Fact]
    public void Database_AllowsOnlyOnePendingAttemptPerOrder()
    {
        using var context = CreateContext();
        var order = new Order { User = TestData.User("pending@example.com"), FullName = "A", PhoneNumber = "1", Country = "EG", City = "C", StreetAddress = "S" };
        order.Payments.Add(new Payment { PaymentStatus = PaymentStatus.Pending, Amount = 1 });
        order.Payments.Add(new Payment { PaymentStatus = PaymentStatus.Pending, Amount = 1 });
        context.Orders.Add(order);

        Assert.Throws<DbUpdateException>(() => context.SaveChanges());
    }

    private static async Task<(ApplicationUser User, Product Product)> SeedAsync(ECommerceDbContext context, int stock)
    {
        var user = TestData.User($"{Guid.NewGuid():N}@example.com");
        var product = TestData.Product("Camera", price: 200m, stock: stock);
        context.AddRange(user, product);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        return (user, product);
    }

    private static Task<int> StockOf(ECommerceDbContext context, int productId) => CheckoutServiceTests.StockOf(context, productId);
}

/// <summary>Payment rules seen through the real HTTP API.</summary>
public sealed class PaymentApiTests : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private readonly ApiFactory _factory = new();

    // A request sent around the frontend (curl, Postman, edited JS) still meets the card number pattern.
    [Fact]
    public async Task CardNumberThatFailsThePattern_Returns400_AndCreatesNoOrder()
    {
        var productId = await _factory.WithDbAsync(async db =>
        {
            var product = TestData.Product("Teapot", price: 200m, stock: 4);
            db.Products.Add(product);
            await db.SaveChangesAsync();
            return product.Id;
        });
        await _factory.CreateUserAsync("jon@example.com", AppRoles.Customer);
        var customer = await _factory.SignInAsync("jon@example.com");
        await customer.PostAsJsonAsync("/api/cart/items", new { productId, quantity = 1 });

        var response = await customer.PostAsJsonAsync("/api/checkout", new
        {
            address = new { fullName = "Jon J", phoneNumber = "+201000000004", countryCode = "EG", city = "Cairo", streetAddress = "5 Nile St" },
            paymentMethod = "MockCard",
            // Stripping the dots would leave a valid test card; the pattern refuses it as sent.
            card = new { number = "4242.4242.4242.4242", expiryMonth = 12, expiryYear = DateTime.UtcNow.Year + 1, cvc = "123", holderName = "Jon J" },
            checkoutId = Guid.NewGuid(),
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(problem.GetProperty("errors").TryGetProperty("Card.Number", out _));
        Assert.Equal(0, await _factory.WithDbAsync(db => db.Orders.CountAsync()));
    }

    [Fact]
    public async Task StatusSentByTheBrowser_IsIgnored_AndRetryingTheSameCheckoutIdReturnsTheSameOrder()
    {
        var productId = await _factory.WithDbAsync(async db =>
        {
            var product = TestData.Product("Kettle", price: 300m, stock: 4);
            db.Products.Add(product);
            await db.SaveChangesAsync();
            return product.Id;
        });
        await _factory.CreateUserAsync("ivy@example.com", AppRoles.Customer);
        var customer = await _factory.SignInAsync("ivy@example.com");
        await customer.PostAsJsonAsync("/api/cart/items", new { productId, quantity = 1 });
        var body = new
        {
            address = new { fullName = "Ivy I", phoneNumber = "+201000000003", countryCode = "EG", city = "Cairo", streetAddress = "4 Nile St" },
            paymentMethod = "MockCard",
            card = new { number = "4000 0000 0000 0002", expiryMonth = 12, expiryYear = DateTime.UtcNow.Year + 1, cvc = "123", holderName = "Ivy I" },
            checkoutId = Guid.NewGuid(),
            // Tampering attempts: the API has no such fields, so they're ignored.
            paymentStatus = "Succeeded",
            orderStatus = "Confirmed",
        };

        var first = await customer.PostAsJsonAsync("/api/checkout", body);
        var again = await customer.PostAsJsonAsync("/api/checkout", body);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var order = (await first.Content.ReadFromJsonAsync<OrderDetailsResponse>(Json))!;
        var repeat = (await again.Content.ReadFromJsonAsync<OrderDetailsResponse>(Json))!;
        Assert.Equal(PaymentStatus.Failed, order.PaymentStatus);
        Assert.Equal(OrderStatus.Pending, order.OrderStatus);
        Assert.Equal(order.Id, repeat.Id);
        Assert.Equal(1, await _factory.WithDbAsync(db => db.Orders.CountAsync()));
        Assert.Equal(4, await _factory.WithDbAsync(db => db.Products.Where(p => p.Id == productId).Select(p => p.StockQuantity).SingleAsync()));
    }

    public void Dispose() => _factory.Dispose();
}
