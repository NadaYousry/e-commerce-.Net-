using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Carts;
using ECommerce.Api.Features.Checkout;
using ECommerce.Api.Features.Delivery;
using ECommerce.Api.Features.Orders;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Tests;

/// <summary>Country-based delivery fees: the country list, the checkout summary and the order snapshot.</summary>
public sealed class DeliveryTests : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private readonly ApiFactory _factory = new();

    [Fact]
    public async Task CountryList_IsPublic_HasOnlyActiveCountries_AndNoFees()
    {
        await _factory.WithDbAsync(db => db.DeliveryCountries.Where(c => c.CountryCode == "JO").ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, false)));

        var response = await _factory.CreateClient().GetAsync("/api/delivery/countries");
        var json = await response.Content.ReadAsStringAsync();
        var countries = JsonSerializer.Deserialize<List<DeliveryCountryResponse>>(json, Json)!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("EG", countries[0].CountryCode);
        Assert.DoesNotContain(countries, c => c.CountryCode == "JO");
        Assert.DoesNotContain("fee", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Cart_HasNoDeliveryFee()
    {
        var (customer, _) = await CustomerWithCartAsync(price: 100m, quantity: 2);

        var json = await customer.GetStringAsync("/api/cart");

        Assert.DoesNotContain("deliveryFee", json);
        Assert.Contains("\"total\":200", json); // products only
    }

    [Fact]
    public async Task Summary_AddsTheChosenCountrysFee_AndChangingCountryChangesIt()
    {
        var (customer, _) = await CustomerWithCartAsync(price: 100m, quantity: 2);

        var egypt = await SummaryAsync(customer, "EG");
        var saudi = await SummaryAsync(customer, "sa"); // case doesn't matter

        Assert.Equal(75m, egypt.DeliveryFee);
        Assert.Equal(275m, egypt.Total);
        Assert.Equal("Egypt", egypt.Delivery.CountryName);
        Assert.Equal(2800m, egypt.Delivery.AmountUntilFreeDelivery);
        Assert.Equal(450m, saudi.DeliveryFee);
        Assert.Equal(650m, saudi.Total);
    }

    [Fact]
    public async Task Summary_IsFreeAboveTheCountrysThreshold()
    {
        var (customer, _) = await CustomerWithCartAsync(price: 1500m, quantity: 2); // 3000 = Egypt's threshold

        var egypt = await SummaryAsync(customer, "EG");

        Assert.Equal(0m, egypt.DeliveryFee);
        Assert.Equal(3000m, egypt.Total);
    }

    [Theory]
    [InlineData("FR")]   // not a delivery country
    [InlineData("JO")]   // exists but delivery is paused
    [InlineData("")]     // nothing chosen
    public async Task Summary_RejectsUnsupportedCountries(string country)
    {
        await _factory.WithDbAsync(db => db.DeliveryCountries.Where(c => c.CountryCode == "JO").ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, false)));
        var (customer, _) = await CustomerWithCartAsync(price: 100m, quantity: 1);

        var response = await customer.GetAsync($"/api/checkout/summary?country={country}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("countryCode", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Checkout_ToAnUnsupportedCountry_CreatesNoOrder_AndKeepsTheCart()
    {
        var (customer, _) = await CustomerWithCartAsync(price: 100m, quantity: 1);

        var response = await customer.PostAsJsonAsync("/api/checkout", CheckoutBody("FR"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("deliver to this country", await response.Content.ReadAsStringAsync());
        Assert.False(await _factory.WithDbAsync(db => db.Orders.AnyAsync()));
        Assert.Equal(1, (await customer.GetFromJsonAsync<CartResponse>("/api/cart", Json))!.ItemCount);
    }

    [Fact]
    public async Task Order_KeepsTheFeeAndCountryItWasPlacedWith_EvenAfterFeesChange()
    {
        var (customer, _) = await CustomerWithCartAsync(price: 100m, quantity: 2);

        var placed = await customer.PostAsJsonAsync("/api/checkout", CheckoutBody("SA"));
        var order = (await placed.Content.ReadFromJsonAsync<OrderDetailsResponse>(Json))!;
        await _factory.WithDbAsync(db => db.DeliveryCountries.Where(c => c.CountryCode == "SA").ExecuteUpdateAsync(s => s.SetProperty(c => c.Fee, 999m)));
        var later = (await customer.GetFromJsonAsync<OrderDetailsResponse>($"/api/orders/{order.Id}", Json))!;

        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        Assert.Equal(450m, later.DeliveryFee);
        Assert.Equal(650m, later.Total);
        Assert.Equal("Saudi Arabia", later.Country);
        Assert.Equal("SA", await _factory.WithDbAsync(db => db.Orders.Select(o => o.CountryCode).SingleAsync()));
    }

    [Fact]
    public async Task Summary_RequiresASignedInCustomer()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/api/checkout/summary?country=EG")).StatusCode);
    }

    private static object CheckoutBody(string countryCode) => new
    {
        address = new { fullName = "Delivery Test", phoneNumber = "+201000000009", countryCode, city = "Cairo", streetAddress = "9 Nile St" },
        paymentMethod = "CashOnDelivery",
        checkoutId = Guid.NewGuid(),
        // Tampering attempts: no such fields, so they're ignored.
        deliveryFee = 0,
        total = 1,
    };

    private static async Task<CheckoutSummaryResponse> SummaryAsync(HttpClient client, string country)
    {
        var response = await client.GetAsync($"/api/checkout/summary?country={country}");
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CheckoutSummaryResponse>(Json))!;
    }

    private async Task<(HttpClient Customer, int ProductId)> CustomerWithCartAsync(decimal price, int quantity)
    {
        var productId = await _factory.WithDbAsync(async db =>
        {
            var product = TestData.Product("Parcel", price: price, stock: 10);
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
