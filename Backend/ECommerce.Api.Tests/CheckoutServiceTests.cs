using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Checkout;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Tests;

public sealed class CheckoutServiceTests : SqliteTestBase
{
    private const string GoodCard = "4242 4242 4242 4242";
    private const string DeclinedCard = "4000 0000 0000 0002";
    private const string NoFundsCard = "4000 0000 0000 9995";

    private static readonly CheckoutAddressRequest Address =
        new("Checkout User", "+201000000000", "EG", "Cairo", "Main Street", "Apartment 7");

    private static CardDetailsRequest Card(string number) =>
        new() { Number = number, ExpiryMonth = 12, ExpiryYear = DateTime.UtcNow.Year + 2, Cvc = "123", HolderName = "Checkout User" };

    // ---------- Totals & delivery ----------

    [Fact]
    public async Task CashOnDelivery_ConfirmsOrder_TakesStock_AndStoresBackendTotals()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Lamp", price: 1000m, stock: 5, discountPercent: 25m));

        var order = await CreateService(context).PlaceWithCartAsync(context, user.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 2)], Address, PaymentMethod.CashOnDelivery));

        Assert.Equal(OrderStatus.Confirmed, order.OrderStatus);
        Assert.Equal(PaymentStatus.Pending, order.PaymentStatus);
        Assert.Equal(2000m, order.Subtotal);       // 2 x 1000 regular price
        Assert.Equal(500m, order.DiscountTotal);   // 25% off
        Assert.Equal(75m, order.DeliveryFee);      // 1500 is under the 3000 threshold
        Assert.Equal(1575m, order.Total);
        Assert.Equal(750m, Assert.Single(order.Items).UnitPrice);
        Assert.Equal(1000m, order.Items[0].OriginalUnitPrice);
        Assert.Equal(3, await StockOf(context, product.Id));
        Assert.Equal([OrderStatus.Pending, OrderStatus.Confirmed], order.StatusHistory.Select(h => h.Status));
    }

    [Fact]
    public async Task Delivery_IsFree_AboveThreshold()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Chair", price: 3000m, stock: 2));

        var order = await CreateService(context).PlaceWithCartAsync(context, user.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 1)], Address, PaymentMethod.CashOnDelivery));

        Assert.Equal(0m, order.DeliveryFee);
        Assert.Equal(3000m, order.Total);
    }

    [Fact]
    public async Task Checkout_RejectsOutOfStockProduct_AndCreatesNoOrder()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Sold Out", stock: 0));

        await Assert.ThrowsAsync<BusinessRuleException>(() => CreateService(context).PlaceWithCartAsync(context, user.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 1)], Address, PaymentMethod.CashOnDelivery)));

        Assert.False(await context.Orders.AnyAsync());
    }

    [Fact]
    public async Task Checkout_StoresBlankOptionalAddressLineAsNull()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Plain", stock: 2));

        var order = await CreateService(context).PlaceWithCartAsync(context, user.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 1)], Address with { BuildingApartmentDetails = "   " }, PaymentMethod.CashOnDelivery));

        Assert.Null(order.BuildingApartmentDetails);
    }

    // ---------- Card payments ----------

    [Fact]
    public async Task CardSuccess_ConfirmsOrder_TakesStock_AndStoresOnlyLast4()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Camera", price: 200m, stock: 5));

        var order = await CreateService(context).PlaceWithCartAsync(context, user.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 2)], Address, PaymentMethod.MockCard, Card(GoodCard)));

        Assert.Equal(OrderStatus.Confirmed, order.OrderStatus);
        Assert.Equal(PaymentStatus.Succeeded, order.PaymentStatus);
        var payment = Assert.Single(order.Payments);
        Assert.Equal("4242", payment.CardLast4);
        Assert.Equal(order.Total, payment.Amount);
        Assert.Equal(3, await StockOf(context, product.Id));
    }

    [Fact]
    public async Task CardDeclined_KeepsOrderPending_RecordsReason_AndDoesNotTouchStock()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Camera", price: 200m, stock: 5));

        var order = await CreateService(context).PlaceWithCartAsync(context, user.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 2)], Address, PaymentMethod.MockCard, Card(NoFundsCard)));

        Assert.Equal(OrderStatus.Pending, order.OrderStatus);
        Assert.Equal(PaymentStatus.Failed, order.PaymentStatus);
        Assert.Contains("insufficient funds", Assert.Single(order.Payments).FailureReason);
        Assert.True(order.CanPay);
        Assert.Equal(5, await StockOf(context, product.Id));
    }

    [Fact]
    public async Task RetryAfterDecline_Succeeds_AndTakesStockExactlyOnce()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Camera", price: 200m, stock: 5));
        var service = CreateService(context);
        var placed = await service.PlaceWithCartAsync(context, user.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 2)], Address, PaymentMethod.MockCard, Card(DeclinedCard)));

        var paid = await service.PayAsync(user.Id, placed.Id, Card(GoodCard));

        Assert.Equal(OrderStatus.Confirmed, paid.OrderStatus);
        Assert.Equal([PaymentStatus.Failed, PaymentStatus.Succeeded], paid.Payments.Select(p => p.PaymentStatus));
        Assert.Equal(3, await StockOf(context, product.Id));
    }

    [Fact]
    public async Task PayingAnAlreadyPaidOrder_IsRejected_AndChargesNothing()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Camera", price: 200m, stock: 5));
        var service = CreateService(context);
        var placed = await service.PlaceWithCartAsync(context, user.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 1)], Address, PaymentMethod.MockCard, Card(GoodCard)));

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => service.PayAsync(user.Id, placed.Id, Card(GoodCard)));

        Assert.Contains("already been paid", error.Message);
        Assert.Equal(1, await context.Payments.CountAsync());
        Assert.Equal(4, await StockOf(context, product.Id));
    }

    [Fact]
    public void Database_RejectsASecondSuccessfulPaymentForTheSameOrder()
    {
        using var context = CreateContext();
        var user = TestData.User("db@example.com");
        var order = new Order { User = user, FullName = "A", PhoneNumber = "1", Country = "EG", City = "C", StreetAddress = "S" };
        order.Payments.Add(new Payment { PaymentStatus = PaymentStatus.Succeeded, Amount = 1 });
        order.Payments.Add(new Payment { PaymentStatus = PaymentStatus.Succeeded, Amount = 1 });
        context.Orders.Add(order);

        // The filtered unique index is the last line of defence against double charging.
        Assert.Throws<DbUpdateException>(() => context.SaveChanges());
    }

    [Fact]
    public async Task Retry_FailsWithoutCharging_WhenStockSoldOutMeanwhile()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Last One", price: 200m, stock: 1));
        var service = CreateService(context);
        var placed = await service.PlaceWithCartAsync(context, user.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 1)], Address, PaymentMethod.MockCard, Card(DeclinedCard)));
        await context.Products.Where(p => p.Id == product.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.StockQuantity, 0));

        var retried = await service.PayAsync(user.Id, placed.Id, Card(GoodCard));

        // The attempt is refused before the card is charged and recorded as failed, with the reason.
        Assert.Equal([PaymentStatus.Failed, PaymentStatus.Failed], retried.Payments.Select(p => p.PaymentStatus));
        Assert.Contains("no longer has enough stock", retried.Payments[^1].FailureReason);
        Assert.Equal(OrderStatus.Pending, retried.OrderStatus);
        Assert.Equal(PaymentStatus.Failed, retried.PaymentStatus);
        Assert.Equal(0, await StockOf(context, product.Id));
    }

    [Theory]
    [InlineData("4242 4242 4242 4242")]
    [InlineData("4242-4242-4242-4242")]
    [InlineData("4242424242424242")]
    public void CardNumberPattern_AcceptsDigitsGroupedBySingleSpacesOrDashes(string number)
    {
        Assert.Equal("4242424242424242", CardValidator.Validate(Card(number), DateTimeOffset.UtcNow));
    }

    [Theory]
    [InlineData("4242.4242.4242.4242")]   // other separators (the digits alone would pass Luhn)
    [InlineData("4242a4242 4242 4242")]   // letters
    [InlineData("4242  4242 4242 4242")]  // doubled separator
    [InlineData(" 4242 4242 4242 4242")]  // leading space
    [InlineData("4242 4242 4242 4242-")]  // trailing separator
    [InlineData("4242 4242 42")]          // fewer than 12 digits
    [InlineData("42424242424242424242")]  // more than 19 digits
    public void CardNumberPattern_RejectsAnythingElse(string number)
    {
        var error = Assert.Throws<RequestValidationException>(() => CardValidator.Validate(Card(number), DateTimeOffset.UtcNow));

        Assert.True(error.Errors.ContainsKey("Card.Number"));
    }

    [Fact]
    public async Task InvalidCardNumber_IsRejectedBeforeAnythingIsSaved()
    {
        await using var context = CreateContext();
        var (user, product) = await SeedAsync(context, TestData.Product("Camera", stock: 5));

        var error = await Assert.ThrowsAsync<RequestValidationException>(() => CreateService(context).PlaceWithCartAsync(context, user.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 1)], Address, PaymentMethod.MockCard, Card("4242 4242 4242 4241"))));

        Assert.True(error.Errors.ContainsKey("Card.Number"));
        Assert.False(await context.Orders.AnyAsync());
    }

    [Fact]
    public async Task CustomerCannotPayAnotherCustomersOrder()
    {
        await using var context = CreateContext();
        var (owner, product) = await SeedAsync(context, TestData.Product("Camera", stock: 5));
        var stranger = TestData.User("stranger@example.com");
        context.Users.Add(stranger);
        await context.SaveChangesAsync();
        var service = CreateService(context);
        var placed = await service.PlaceWithCartAsync(context, owner.Id, new CartCheckout(
            [new CheckoutLineRequest(product.Id, 1)], Address, PaymentMethod.MockCard, Card(DeclinedCard)));

        await Assert.ThrowsAsync<NotFoundException>(() => service.PayAsync(stranger.Id, placed.Id, Card(GoodCard)));
    }

    private static CheckoutService CreateService(ECommerceDbContext context) => TestCheckout.CreateService(context);

    private static async Task<(ApplicationUser User, Product Product)> SeedAsync(ECommerceDbContext context, Product product)
    {
        var user = TestData.User($"{Guid.NewGuid():N}@example.com");
        context.Users.Add(user);
        context.Products.Add(product);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        return (user, product);
    }

    internal static Task<int> StockOf(ECommerceDbContext context, int productId) =>
        context.Products.AsNoTracking().Where(p => p.Id == productId).Select(p => p.StockQuantity).SingleAsync();
}
