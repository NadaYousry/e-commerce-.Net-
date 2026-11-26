using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Orders;
using ECommerce.Api.Infrastructure.Email;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Tests;

/// <summary>Templates render the right data, safely.</summary>
public sealed class EmailTemplateTests
{
    private readonly EmailTemplateRenderer _renderer = new(Options.Create(new EmailOptions { StoreName = "Atelier", StorefrontUrl = "https://shop.test" }), TimeProvider.System);

    [Fact]
    public void Render_FillsPlaceholders_WrapsTheLayout_AndBuildsAPlainTextCopy()
    {
        var email = _renderer.Render("WelcomeEmail", "Welcome to Atelier", new EmailTemplateModel().Set("CustomerName", "Nour").Set("Email", "nour@example.com"));

        Assert.Contains("Welcome, Nour!", email.HtmlBody);
        Assert.Contains("href=\"https://shop.test\"", email.HtmlBody);        // storefront link
        Assert.Contains("<title>Welcome to Atelier</title>", email.HtmlBody);  // layout
        Assert.DoesNotContain("{{", email.HtmlBody);
        Assert.Contains("Welcome, Nour!", email.TextBody);
        Assert.DoesNotContain("<", email.TextBody);
    }

    [Fact]
    public void Values_AreHtmlEncoded_AndNeverReadAsPlaceholders()
    {
        var html = _renderer.RenderFragment("OrderItemRow", new EmailTemplateModel()
            .Set("ProductName", "<script>alert(1)</script> {{LineTotal}}")
            .Set("UnitPrice", "EGP 1.00").Set("Quantity", "1").Set("LineTotal", "EGP 1.00"));

        Assert.Contains("&lt;script&gt;", html);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("{{LineTotal}}", html); // the customer's text stays text
    }

    [Fact]
    public void MissingValue_IsAnErrorInsteadOfASentPlaceholder()
    {
        Assert.Throws<InvalidOperationException>(() => _renderer.RenderFragment("OrderItemRow", new EmailTemplateModel().Set("ProductName", "Lamp")));
    }
}

/// <summary>Which business events queue which emails, with what content.</summary>
public sealed class EmailNotificationTests : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private readonly ApiFactory _factory = new();

    [Fact]
    public async Task Registration_QueuesOneWelcomeEmail()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/register", new { displayName = "Rana <b>R</b>", email = "rana@example.com", password = "Password123!" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var email = Assert.Single(await OutboxAsync());
        Assert.Equal("Welcome", email.Type);
        Assert.Equal("rana@example.com", email.ToAddress);
        Assert.Contains("Welcome, Rana &lt;b&gt;R&lt;/b&gt;!", email.HtmlBody);
        Assert.Contains("http://localhost:5173", email.HtmlBody);
        Assert.Equal(EmailStatus.Pending, email.Status);
    }

    [Fact]
    public async Task FailedRegistration_QueuesNothing()
    {
        await _factory.CreateClient().PostAsJsonAsync("/api/auth/register", new { displayName = "Weak", email = "weak@example.com", password = "short" });

        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task CashOnDeliveryOrder_QueuesAConfirmationWithThePersistedOrderData()
    {
        var (customer, _) = await CustomerWithCartAsync("Brass Lamp", price: 1000m, quantity: 2, discountPercent: 10m);

        var order = await CheckoutAsync(customer, "CashOnDelivery");

        var email = Assert.Single(await OutboxAsync(), m => m.Type == "OrderConfirmation");
        Assert.Equal($"Order #{order.Id} confirmed", email.Subject);
        foreach (var expected in new[]
        {
            $"#{order.Id}", "Brass Lamp", ">2<",       // order number, product and quantity
            "EGP 2,000.00", "EGP 200.00",              // subtotal and discount
            "EGP 75.00", "Delivery to Egypt",          // delivery fee for the chosen country
            "EGP 1,875.00",                            // total
            "Pay on delivery",                         // payment status
            "7 Nile Street", "Cairo, Egypt",           // shipping address
        })
        {
            Assert.Contains(expected, email.HtmlBody);
        }
    }

    [Fact]
    public async Task FailedCardPayment_SendsNoConfirmation_AndTheSuccessfulRetrySendsExactlyOne()
    {
        var (customer, _) = await CustomerWithCartAsync("Camera", price: 500m, quantity: 1);

        var order = await CheckoutAsync(customer, "MockCard", "4000 0000 0000 0002");
        Assert.Equal(PaymentStatus.Failed, order.PaymentStatus);
        Assert.Empty(await OutboxAsync());

        var paid = await customer.PostAsJsonAsync($"/api/orders/{order.Id}/payments", new { card = Card("4242 4242 4242 4242") });
        var again = await customer.PostAsJsonAsync($"/api/orders/{order.Id}/payments", new { card = Card("4242 4242 4242 4242") });

        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode); // already paid
        var email = Assert.Single(await OutboxAsync());
        Assert.Contains("Payment successful", email.HtmlBody);
        Assert.Contains("card ending in 4242", email.HtmlBody);
    }

    [Fact]
    public async Task Cancellation_QueuesAnEmailWithTheRefundDetails()
    {
        var (customer, _) = await CustomerWithCartAsync("Vase", price: 300m, quantity: 1);
        var order = await CheckoutAsync(customer, "MockCard", "4242 4242 4242 4242");

        var cancel = await customer.PostAsync($"/api/orders/{order.Id}/cancel", null);
        await customer.PostAsync($"/api/orders/{order.Id}/cancel", null); // a retry can't send a second email

        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        var email = Assert.Single(await OutboxAsync(), m => m.Type == "OrderCancellation");
        Assert.Equal($"Order #{order.Id} cancelled", email.Subject);
        Assert.Contains("EGP 375.00 refunded", email.HtmlBody);
        Assert.Contains("card ending in 4242", email.HtmlBody);
    }

    [Fact]
    public async Task CancellingACashOrder_SaysNothingWasCharged()
    {
        var (customer, _) = await CustomerWithCartAsync("Rug", price: 300m, quantity: 1);
        var order = await CheckoutAsync(customer, "CashOnDelivery");

        await customer.PostAsync($"/api/orders/{order.Id}/cancel", null);

        Assert.Contains("you haven&#39;t been charged", Assert.Single(await OutboxAsync(), m => m.Type == "OrderCancellation").HtmlBody);
    }

    [Fact]
    public async Task OutForDelivery_SetByAnEditor_QueuesOneEmailWithTheAmountToHaveReady()
    {
        var (customer, _) = await CustomerWithCartAsync("Mirror", price: 400m, quantity: 1);
        var order = await CheckoutAsync(customer, "CashOnDelivery");
        await _factory.CreateUserAsync("editor@example.com", AppRoles.Editor);
        var editor = await _factory.SignInAsync("editor@example.com");

        foreach (var status in new[] { "Preparing", "Shipped" })
        {
            Assert.Equal(HttpStatusCode.OK, (await editor.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status })).StatusCode);
        }

        Assert.DoesNotContain(await OutboxAsync(), m => m.Type == "OrderOutForDelivery"); // not for Preparing or Shipped

        var outForDelivery = await editor.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status = "OutForDelivery" });
        var delivered = await editor.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status = "Delivered" });

        Assert.Equal(HttpStatusCode.OK, outForDelivery.StatusCode);
        Assert.Equal(HttpStatusCode.OK, delivered.StatusCode);
        var email = Assert.Single(await OutboxAsync(), m => m.Type == "OrderOutForDelivery");
        Assert.Equal($"Order #{order.Id} is out for delivery", email.Subject);
        Assert.Contains("Please have EGP 475.00 ready for the courier.", email.HtmlBody);
        Assert.Contains("7 Nile Street", email.HtmlBody);
        Assert.Contains($"/orders/{order.Id}", email.HtmlBody);
    }

    // ---------- Helpers ----------

    private Task<List<EmailOutboxMessage>> OutboxAsync() => _factory.WithDbAsync(db => db.EmailOutbox.AsNoTracking().OrderBy(m => m.Id).ToListAsync());

    private static object Card(string number) => new { number, expiryMonth = 12, expiryYear = DateTime.UtcNow.Year + 1, cvc = "123", holderName = "Test Buyer" };

    private static async Task<OrderDetailsResponse> CheckoutAsync(HttpClient customer, string paymentMethod, string? card = null)
    {
        var response = await customer.PostAsJsonAsync("/api/checkout", new
        {
            address = new { fullName = "Test Buyer", phoneNumber = "+201000000010", countryCode = "EG", city = "Cairo", streetAddress = "7 Nile Street" },
            paymentMethod,
            card = card is null ? null : Card(card),
            checkoutId = Guid.NewGuid(),
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderDetailsResponse>(Json))!;
    }

    private async Task<(HttpClient Customer, int ProductId)> CustomerWithCartAsync(string name, decimal price, int quantity, decimal? discountPercent = null)
    {
        var productId = await _factory.WithDbAsync(async db =>
        {
            var product = TestData.Product(name, price: price, stock: 10, discountPercent: discountPercent);
            db.Products.Add(product);
            await db.SaveChangesAsync();
            return product.Id;
        });
        var email = $"{Guid.NewGuid():N}@example.com";
        await _factory.CreateUserAsync(email, AppRoles.Customer);
        var customer = await _factory.SignInAsync(email);
        (await customer.PostAsJsonAsync("/api/cart/items", new { productId, quantity })).EnsureSuccessStatusCode();
        return (customer, productId);
    }

    public void Dispose() => _factory.Dispose();
}

/// <summary>Sending from the outbox: retries, giving up, and never affecting the business operation.</summary>
public sealed class EmailOutboxTests : SqliteTestBase
{
    [Fact]
    public async Task DueEmails_AreSent_AndMarkedSent()
    {
        await using var context = CreateContext();
        var sender = new RecordingSender();
        AddMessage(context, "a@example.com");
        AddMessage(context, "b@example.com");
        await context.SaveChangesAsync();

        var sent = await Processor(context, sender).SendDueAsync();

        Assert.Equal(2, sent);
        Assert.Equal(["a@example.com", "b@example.com"], sender.Sent.Select(m => m.ToAddress));
        Assert.All(await context.EmailOutbox.ToListAsync(), m => Assert.Equal(EmailStatus.Sent, m.Status));
    }

    [Fact]
    public async Task FailedSend_IsRetriedLater_ThenGivenUp()
    {
        await using var context = CreateContext();
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var sender = new RecordingSender { Fail = true };
        AddMessage(context, "a@example.com", clock.Now);
        await context.SaveChangesAsync();
        var processor = Processor(context, sender, clock, maxAttempts: 2);

        await processor.SendDueAsync();
        var message = await context.EmailOutbox.SingleAsync();
        Assert.Equal(EmailStatus.Pending, message.Status);
        Assert.Equal(1, message.Attempts);
        Assert.Equal("SMTP server unavailable", message.LastError);
        Assert.True(message.NextAttemptAtUtc > clock.Now);

        await processor.SendDueAsync(); // not due yet: nothing happens
        Assert.Equal(1, message.Attempts);

        clock.Now = clock.Now.AddMinutes(5);
        await processor.SendDueAsync();
        Assert.Equal(EmailStatus.Failed, message.Status);
        Assert.Equal(2, message.Attempts);
    }

    private static EmailOutboxProcessor Processor(ECommerceDbContext context, IEmailSender sender, TimeProvider? clock = null, int maxAttempts = 6) =>
        new(context, sender, Options.Create(new EmailOptions { Outbox = new OutboxOptions { MaxAttempts = maxAttempts } }), clock ?? TimeProvider.System, NullLogger<EmailOutboxProcessor>.Instance);

    private static void AddMessage(ECommerceDbContext context, string to, DateTimeOffset? due = null) =>
        context.EmailOutbox.Add(new EmailOutboxMessage
        {
            Type = "Test",
            DeduplicationKey = $"test:{Guid.NewGuid()}",
            ToAddress = to,
            Subject = "Hello",
            HtmlBody = "<p>Hello</p>",
            TextBody = "Hello",
            CreatedAtUtc = DateTimeOffset.UtcNow,
            NextAttemptAtUtc = due ?? DateTimeOffset.UtcNow.AddSeconds(-1),
        });

    private sealed class RecordingSender : IEmailSender
    {
        public bool Fail { get; init; }
        public List<EmailMessage> Sent { get; } = [];

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            if (Fail)
            {
                throw new IOException("SMTP server unavailable");
            }

            Sent.Add(message);
            return Task.CompletedTask;
        }
    }
}
