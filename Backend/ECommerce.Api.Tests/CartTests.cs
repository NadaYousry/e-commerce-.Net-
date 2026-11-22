using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ECommerce.Api.Domain;
using ECommerce.Api.Entities;
using ECommerce.Api.Features.Carts;
using ECommerce.Api.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Tests;

/// <summary>
/// The anonymous cart end to end, over real HTTP. The test HttpClient keeps cookies like a browser does,
/// so "the same client" means "the same browser".
/// </summary>
public sealed class CartTests : IDisposable
{
    private const string Password = "Password123!";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private readonly ApiFactory _factory = new();

    // ---------- Guests ----------

    [Fact]
    public async Task Guest_CanAddToCart_WithoutAnAccount_AndTheCookieKeepsTheCart()
    {
        var lampId = await CreateProductAsync("Lamp", stock: 10);
        var browser = _factory.CreateClient();

        var added = await browser.PostAsJsonAsync("/api/cart/items", new { productId = lampId, quantity = 2 });

        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        var rawCookie = Assert.Single(added.Headers.GetValues("Set-Cookie"));
        var setCookie = rawCookie.ToLowerInvariant();
        Assert.StartsWith($"{GuestCartCookie.CookieName}=", setCookie);
        Assert.Contains("httponly", setCookie);
        Assert.Contains("samesite=lax", setCookie);
        Assert.Contains("path=/api", setCookie);

        // A later request from the same browser (a refresh, another page) sees the same cart.
        var cart = await GetCartAsync(browser);
        Assert.Equal(2, cart.ItemCount);
        Assert.Equal(lampId, Assert.Single(cart.Lines).ProductId);

        // A different browser has its own (empty) cart.
        Assert.Equal(0, (await GetCartAsync(_factory.CreateClient())).ItemCount);

        // Only a hash of the cookie value is stored.
        var cookieValue = rawCookie.Split(';')[0].Split('=', 2)[1];
        var stored = await _factory.WithDbAsync(db => db.Carts.SingleAsync());
        Assert.Null(stored.UserId);
        Assert.NotEqual(cookieValue, stored.GuestTokenHash, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(GuestCartCookie.Hash(cookieValue), stored.GuestTokenHash, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ViewingAnEmptyCart_CreatesNoCookieAndNoCart()
    {
        var response = await _factory.CreateClient().GetAsync("/api/cart");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.False(await _factory.WithDbAsync(db => db.Carts.AnyAsync()));
    }

    [Fact]
    public async Task MalformedCookie_IsIgnored_AndNeverMatchesAnotherCart()
    {
        var lampId = await CreateProductAsync("Lamp", stock: 10);
        await _factory.CreateClient().PostAsJsonAsync("/api/cart/items", new { productId = lampId, quantity = 1 });
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

        var request = new HttpRequestMessage(HttpMethod.Get, "/api/cart");
        request.Headers.Add("Cookie", $"{GuestCartCookie.CookieName}=../../appsettings.json");
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(0, (await response.Content.ReadFromJsonAsync<CartResponse>(Json))!.ItemCount);
    }

    [Fact]
    public async Task Adding_IsCappedAtStock_AndUnavailableProductsAreRejected()
    {
        var scarceId = await CreateProductAsync("Scarce", stock: 3);
        var soldOutId = await CreateProductAsync("Sold Out", stock: 0);
        var hiddenId = await CreateProductAsync("Hidden", stock: 5, isActive: false);
        var browser = _factory.CreateClient();

        await browser.PostAsJsonAsync("/api/cart/items", new { productId = scarceId, quantity = 2 });
        var capped = await (await browser.PostAsJsonAsync("/api/cart/items", new { productId = scarceId, quantity = 5 }))
            .Content.ReadFromJsonAsync<CartResponse>(Json);

        Assert.Equal(3, Assert.Single(capped!.Lines).Quantity);
        Assert.Contains(capped.Notices, notice => notice.Contains("Only 3"));
        Assert.Equal(HttpStatusCode.Conflict, (await browser.PostAsJsonAsync("/api/cart/items", new { productId = soldOutId, quantity = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.PostAsJsonAsync("/api/cart/items", new { productId = hiddenId, quantity = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync("/api/cart/items", new { productId = scarceId, quantity = 0 })).StatusCode);
    }

    [Fact]
    public async Task Guest_CanChangeQuantity_Remove_AndClear()
    {
        var lampId = await CreateProductAsync("Lamp", stock: 10);
        var vaseId = await CreateProductAsync("Vase", stock: 10);
        var browser = _factory.CreateClient();
        await browser.PostAsJsonAsync("/api/cart/items", new { productId = lampId, quantity = 1 });
        await browser.PostAsJsonAsync("/api/cart/items", new { productId = vaseId, quantity = 1 });

        var updated = await (await browser.PutAsJsonAsync($"/api/cart/items/{lampId}", new { quantity = 4 })).Content.ReadFromJsonAsync<CartResponse>(Json);
        Assert.Equal(5, updated!.ItemCount);

        var removed = await (await browser.DeleteAsync($"/api/cart/items/{vaseId}")).Content.ReadFromJsonAsync<CartResponse>(Json);
        Assert.Equal(lampId, Assert.Single(removed!.Lines).ProductId);

        // Setting a quantity of 0 removes the line.
        var emptied = await (await browser.PutAsJsonAsync($"/api/cart/items/{lampId}", new { quantity = 0 })).Content.ReadFromJsonAsync<CartResponse>(Json);
        Assert.Empty(emptied!.Lines);

        await browser.PostAsJsonAsync("/api/cart/items", new { productId = vaseId, quantity = 2 });
        Assert.Equal(HttpStatusCode.OK, (await browser.DeleteAsync("/api/cart")).StatusCode);
        Assert.Equal(0, (await GetCartAsync(browser)).ItemCount);
    }

    // ---------- Signing in, registering and signing out ----------

    [Fact]
    public async Task SignIn_MergesGuestCartIntoCustomerCart_AddingUpQuantities()
    {
        var lampId = await CreateProductAsync("Lamp", stock: 10);
        var vaseId = await CreateProductAsync("Vase", stock: 10);
        await _factory.CreateUserAsync("dina@example.com", AppRoles.Customer);

        // Dina's account already has a lamp in its cart (added from another device).
        var otherDevice = await _factory.SignInAsync("dina@example.com");
        await otherDevice.PostAsJsonAsync("/api/cart/items", new { productId = lampId, quantity = 1 });

        // On this browser she shops as a guest first.
        var browser = _factory.CreateClient();
        await browser.PostAsJsonAsync("/api/cart/items", new { productId = lampId, quantity = 2 });
        await browser.PostAsJsonAsync("/api/cart/items", new { productId = vaseId, quantity = 1 });

        var auth = await LoginAsync(browser, "dina@example.com");

        Assert.Null(auth.CartNotices);
        var cart = await GetCartAsync(browser);
        Assert.Equal(3, cart.Lines.Single(line => line.ProductId == lampId).Quantity); // 1 + 2, one line
        Assert.Equal(1, cart.Lines.Single(line => line.ProductId == vaseId).Quantity);
        Assert.False(await _factory.WithDbAsync(db => db.Carts.AnyAsync(c => c.GuestTokenHash != null)));
        Assert.Equal(4, (await GetCartAsync(otherDevice)).ItemCount); // same account cart everywhere
    }

    [Fact]
    public async Task SignInMerge_CapsAtStock_AndDropsProductsThatAreNoLongerSold()
    {
        var scarceId = await CreateProductAsync("Scarce", stock: 3);
        var retiredId = await CreateProductAsync("Retired", stock: 5);
        await _factory.CreateUserAsync("emad@example.com", AppRoles.Customer);
        var otherDevice = await _factory.SignInAsync("emad@example.com");
        await otherDevice.PostAsJsonAsync("/api/cart/items", new { productId = scarceId, quantity = 2 });

        var browser = _factory.CreateClient();
        await browser.PostAsJsonAsync("/api/cart/items", new { productId = scarceId, quantity = 2 });
        await browser.PostAsJsonAsync("/api/cart/items", new { productId = retiredId, quantity = 1 });
        await _factory.WithDbAsync(db => db.Products.Where(p => p.Id == retiredId).ExecuteUpdateAsync(s => s.SetProperty(p => p.IsActive, false)));

        var auth = await LoginAsync(browser, "emad@example.com");

        Assert.NotNull(auth.CartNotices);
        Assert.Contains(auth.CartNotices!, notice => notice.Contains("Only 3 of “Scarce”"));
        Assert.Contains(auth.CartNotices!, notice => notice.Contains("“Retired” is no longer available"));
        var line = Assert.Single((await GetCartAsync(browser)).Lines);
        Assert.Equal(scarceId, line.ProductId);
        Assert.Equal(3, line.Quantity);
    }

    [Fact]
    public async Task SignOut_KeepsTheCartInTheBrowser_AndSigningInAgainDoesNotDoubleIt()
    {
        var lampId = await CreateProductAsync("Lamp", stock: 10);
        await _factory.CreateUserAsync("farid@example.com", AppRoles.Customer);
        var browser = _factory.CreateClient();
        await LoginAsync(browser, "farid@example.com");
        await browser.PostAsJsonAsync("/api/cart/items", new { productId = lampId, quantity = 2 });

        var logout = await browser.PostAsync("/api/auth/logout", null);
        browser.DefaultRequestHeaders.Authorization = null; // the frontend forgets the token

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(2, (await GetCartAsync(browser)).ItemCount); // still there as a guest

        await LoginAsync(browser, "farid@example.com");
        Assert.Equal(2, (await GetCartAsync(browser)).ItemCount); // back on the account, not 4
    }

    [Fact]
    public async Task Registering_KeepsTheCartBuiltAsAGuest()
    {
        var lampId = await CreateProductAsync("Lamp", stock: 10);
        var browser = _factory.CreateClient();
        await browser.PostAsJsonAsync("/api/cart/items", new { productId = lampId, quantity = 2 });

        var response = await browser.PostAsJsonAsync("/api/auth/register", new { displayName = "Gina", email = "gina@example.com", password = Password });
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
        browser.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(2, (await GetCartAsync(browser)).ItemCount);
        Assert.True(await _factory.WithDbAsync(db => db.Carts.AnyAsync(c => c.User!.Email == "gina@example.com")));
    }

    // ---------- Access rules ----------

    [Fact]
    public async Task Admins_HaveNoCart()
    {
        await _factory.CreateUserAsync("boss@example.com", AppRoles.Admin);
        var admin = await _factory.SignInAsync("boss@example.com");

        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/cart")).StatusCode);
    }

    [Fact]
    public async Task RejectedToken_Gets401_InsteadOfSilentlyShowingTheGuestCart()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-real-token");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/cart")).StatusCode);
    }

    [Fact]
    public async Task Checkout_WithAnEmptyCart_IsRejected()
    {
        await _factory.CreateUserAsync("hana@example.com", AppRoles.Customer);
        var customer = await _factory.SignInAsync("hana@example.com");

        var response = await customer.PostAsJsonAsync("/api/checkout", new
        {
            address = new { fullName = "Hana H", phoneNumber = "+201000000002", countryCode = "EG", city = "Cairo", streetAddress = "3 Nile St" },
            paymentMethod = "CashOnDelivery",
            checkoutId = Guid.NewGuid(),
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(await _factory.WithDbAsync(db => db.Orders.AnyAsync()));
    }

    // ---------- Helpers ----------

    private Task<int> CreateProductAsync(string name, int stock, bool isActive = true) =>
        _factory.WithDbAsync(async db =>
        {
            var product = TestData.Product(name, price: 100m, stock: stock, isActive: isActive);
            db.Products.Add(product);
            await db.SaveChangesAsync();
            return product.Id;
        });

    private static async Task<CartResponse> GetCartAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<CartResponse>("/api/cart", Json))!;

    /// <summary>Signs in on an existing client, so its guest cookie is sent along (like a real browser).</summary>
    private static async Task<AuthResponse> LoginAsync(HttpClient client, string email)
    {
        client.DefaultRequestHeaders.Authorization = null;
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.Token);
        return auth;
    }

    public void Dispose() => _factory.Dispose();
}

/// <summary>Rules enforced by the database and the cleanup job.</summary>
public sealed class CartStorageTests : SqliteTestBase
{
    [Fact]
    public async Task Cleanup_DeletesOnlyGuestCartsUntouchedForTooLong()
    {
        await using var context = CreateContext();
        var product = TestData.Product("Lamp", stock: 5);
        var user = TestData.User("owner@example.com");
        context.AddRange(product, user);
        await context.SaveChangesAsync();
        var now = DateTimeOffset.UtcNow;
        Cart NewCart(Guid? userId, string? hash, DateTimeOffset updated)
        {
            var cart = new Cart { UserId = userId, GuestTokenHash = hash, CreatedAtUtc = updated, UpdatedAtUtc = updated };
            cart.Items.Add(new CartItem { ProductId = product.Id, Quantity = 1, AddedAtUtc = updated });
            return cart;
        }

        context.Carts.AddRange(
            NewCart(null, "OLD", now.AddDays(-40)),
            NewCart(null, "RECENT", now.AddDays(-5)),
            NewCart(user.Id, null, now.AddDays(-400))); // customers' carts never expire
        await context.SaveChangesAsync();

        var deleted = await TestCheckout.CartService(context).DeleteAbandonedGuestCartsAsync(now.AddDays(-30));

        Assert.Equal(1, deleted);
        Assert.Equal(["RECENT", null], await context.Carts.AsNoTracking().OrderBy(c => c.Id).Select(c => c.GuestTokenHash).ToListAsync());
        Assert.Equal(2, await context.CartItems.CountAsync());
    }

    [Fact]
    public async Task Database_RequiresExactlyOneCartOwner()
    {
        await using var context = CreateContext();
        var user = TestData.User("both@example.com");
        context.Users.Add(user);
        await context.SaveChangesAsync();
        var now = DateTimeOffset.UtcNow;

        context.Carts.Add(new Cart { UserId = user.Id, GuestTokenHash = "ABC", CreatedAtUtc = now, UpdatedAtUtc = now });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        context.ChangeTracker.Clear();
        context.Carts.Add(new Cart { CreatedAtUtc = now, UpdatedAtUtc = now });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }
}
