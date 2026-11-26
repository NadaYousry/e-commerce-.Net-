using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Auth;
using ECommerce.Api.Features.Orders;

namespace ECommerce.Api.Tests;

/// <summary>End-to-end HTTP tests: these prove the backend enforces access, not just the UI.</summary>
public sealed class AuthorizationTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    [Theory]
    [InlineData("GET", "/api/admin/products")]
    [InlineData("GET", "/api/admin/users")]
    [InlineData("GET", "/api/admin/categories")]
    [InlineData("GET", "/api/orders")]
    public async Task AnonymousRequests_ToProtectedEndpoints_Return401(string method, string url)
    {
        var response = await _factory.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), url));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Customer_CannotUseAdminApis()
    {
        var customer = await _factory.CreateUserAsync("customer@example.com", AppRoles.Customer);
        var client = await _factory.SignInAsync("customer@example.com");

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/admin/categories", new { name = "Hacked" })).StatusCode);
        // Not even to promote themselves.
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/admin/users/{customer.Id}/role", new { role = "Admin" })).StatusCode);
    }

    [Fact]
    public async Task Admin_CanUseAdminApis_ButCannotCheckout()
    {
        await _factory.CreateUserAsync("admin@example.com", AppRoles.Admin);
        var client = await _factory.SignInAsync("admin@example.com");

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/orders")).StatusCode);
    }

    [Fact]
    public async Task PublicRegistration_AlwaysCreatesCustomer_EvenIfRoleIsPosted()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            displayName = "  Sneaky  ",
            email = "  sneaky@example.com ",
            password = "Password123!",
            role = "Admin", // over-posting attempt: RegisterRequest has no Role property, so this is ignored
        });

        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.Equal([AppRoles.Customer], auth!.Roles);
        Assert.Equal("Sneaky", auth.DisplayName);       // trimmed by the global JSON converter
        Assert.Equal("sneaky@example.com", auth.Email);
    }

    [Fact]
    public async Task DeactivatedUser_IsSignedOutImmediately_AndCannotSignInAgain()
    {
        await _factory.CreateUserAsync("admin@example.com", AppRoles.Admin);
        var customer = await _factory.CreateUserAsync("customer@example.com", AppRoles.Customer);
        var admin = await _factory.SignInAsync("admin@example.com");
        var customerClient = await _factory.SignInAsync("customer@example.com");
        Assert.Equal(HttpStatusCode.OK, (await customerClient.GetAsync("/api/orders")).StatusCode);

        var deactivate = await admin.PutAsJsonAsync($"/api/admin/users/{customer.Id}/status", new { isActive = false });
        deactivate.EnsureSuccessStatusCode();

        // Same, still unexpired token: rejected because the security stamp changed.
        Assert.Equal(HttpStatusCode.Unauthorized, (await customerClient.GetAsync("/api/orders")).StatusCode);
        var login = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { email = "customer@example.com", password = "Password123!" });
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
    }

    [Fact]
    public async Task RoleChange_TakesEffectOnNextSignIn_AndOldTokenIsRejected()
    {
        await _factory.CreateUserAsync("admin@example.com", AppRoles.Admin);
        var editor = await _factory.CreateUserAsync("editor@example.com", AppRoles.Editor);
        var admin = await _factory.SignInAsync("admin@example.com");
        var oldClient = await _factory.SignInAsync("editor@example.com");
        Assert.Equal(HttpStatusCode.Forbidden, (await oldClient.GetAsync("/api/admin/users")).StatusCode);

        (await admin.PutAsJsonAsync($"/api/admin/users/{editor.Id}/role", new { role = "Admin" })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await oldClient.GetAsync("/api/admin/products")).StatusCode);
        var newClient = await _factory.SignInAsync("editor@example.com");
        Assert.Equal(HttpStatusCode.OK, (await newClient.GetAsync("/api/admin/users")).StatusCode);
    }

    [Fact]
    public async Task Editor_ManagesCatalogAndOrders_ButNotUsersOrRevenue()
    {
        await _factory.CreateUserAsync("editor@example.com", AppRoles.Editor);
        var editor = await _factory.SignInAsync("editor@example.com");

        var category = await editor.PostAsJsonAsync("/api/admin/categories", new { name = "Lamps" });
        Assert.Equal(HttpStatusCode.Created, category.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await editor.GetAsync("/api/admin/products")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await editor.GetAsync("/api/admin/orders")).StatusCode);

        // The editor's overview includes orders, but never revenue or customer counts.
        var overview = await editor.GetAsync("/api/admin/stats/catalog");
        Assert.Equal(HttpStatusCode.OK, overview.StatusCode);
        var overviewJson = await overview.Content.ReadAsStringAsync();
        Assert.Contains("\"orderCount\"", overviewJson);
        Assert.Contains("\"ordersByStatus\"", overviewJson);
        Assert.Contains("\"recentOrders\"", overviewJson);
        Assert.DoesNotContain("\"revenue\"", overviewJson);
        Assert.DoesNotContain("\"customerCount\"", overviewJson);

        Assert.Equal(HttpStatusCode.Forbidden, (await editor.GetAsync("/api/admin/stats")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.GetAsync("/api/admin/roles")).StatusCode);
        // Staff don't shop.
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.GetAsync("/api/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.GetAsync("/api/cart")).StatusCode);
    }

    [Fact]
    public async Task Admin_CanCreateStaff_ButNotCustomers()
    {
        await _factory.CreateUserAsync("admin@example.com", AppRoles.Admin);
        var admin = await _factory.SignInAsync("admin@example.com");

        var editor = await admin.PostAsJsonAsync("/api/admin/users", new { displayName = "Ed", email = "ed@example.com", password = "Password123!", role = "Editor" });
        var customer = await admin.PostAsJsonAsync("/api/admin/users", new { displayName = "Cu", email = "cu@example.com", password = "Password123!", role = "Customer" });

        Assert.Equal(HttpStatusCode.Created, editor.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, customer.StatusCode);
    }

    [Fact]
    public async Task Admin_CannotChangeOwnRole_OverHttp()
    {
        var admin = await _factory.CreateUserAsync("admin@example.com", AppRoles.Admin);
        await _factory.CreateUserAsync("second.admin@example.com", AppRoles.Admin);
        var client = await _factory.SignInAsync("admin@example.com");

        var response = await client.PutAsJsonAsync($"/api/admin/users/{admin.Id}/role", new { role = "Editor" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task AssigningUnknownRole_ReturnsValidationError()
    {
        await _factory.CreateUserAsync("admin@example.com", AppRoles.Admin);
        var customer = await _factory.CreateUserAsync("customer@example.com", AppRoles.Customer);
        var client = await _factory.SignInAsync("admin@example.com");

        var response = await client.PutAsJsonAsync($"/api/admin/users/{customer.Id}/role", new { role = "Owner" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Customers_CannotSeeOrPayOrCancelEachOthersOrders()
    {
        var productId = await _factory.WithDbAsync(async db =>
        {
            var product = TestData.Product("Shared Lamp", price: 400m, stock: 10);
            db.Products.Add(product);
            await db.SaveChangesAsync();
            return product.Id;
        });
        await _factory.CreateUserAsync("alice@example.com", AppRoles.Customer);
        await _factory.CreateUserAsync("bob@example.com", AppRoles.Customer);
        var alice = await _factory.SignInAsync("alice@example.com");
        var bob = await _factory.SignInAsync("bob@example.com");

        (await alice.PostAsJsonAsync("/api/cart/items", new { productId, quantity = 1 })).EnsureSuccessStatusCode();
        var checkout = await alice.PostAsJsonAsync("/api/checkout", new
        {
            // Attempted tampering: checkout ignores client-sent items and orders what's in the server cart.
            items = new[] { new { productId, quantity = 99 } },
            address = new { fullName = "  Alice Smith ", phoneNumber = "+201000000000", countryCode = "EG", city = " Cairo ", streetAddress = "1 Nile St", buildingApartmentDetails = " " },
            paymentMethod = "CashOnDelivery",
            checkoutId = Guid.NewGuid(),
            // Attempted tampering: these fields don't exist on CheckoutRequest and are ignored.
            total = 1,
            deliveryFee = 0,
        });
        Assert.Equal(HttpStatusCode.Created, checkout.StatusCode);
        var order = (await checkout.Content.ReadFromJsonAsync<OrderDetailsResponse>(Json))!;
        Assert.Equal(475m, order.Total);            // 400 + 75 delivery, computed by the server
        Assert.Equal("Alice Smith", order.FullName); // trimmed
        Assert.Equal("Cairo", order.City);
        Assert.Null(order.BuildingApartmentDetails); // blank optional value stored as null
        Assert.Equal(1, Assert.Single(order.Items).Quantity); // from the cart, not the tampered request
        var cartAfter = await alice.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/cart");
        Assert.Equal(0, cartAfter.GetProperty("itemCount").GetInt32()); // the cart became the order

        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync($"/api/orders/{order.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/orders/{order.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"/api/orders/{order.Id}/cancel", null)).StatusCode);
        var bobsOrders = await bob.GetFromJsonAsync<List<OrderSummaryResponse>>("/api/orders", Json);
        Assert.Empty(bobsOrders!);
    }

    [Fact]
    public async Task Admin_ManagesAllOrders_ButCustomersCannotUseAdminOrderApi()
    {
        var productId = await _factory.WithDbAsync(async db =>
        {
            var product = TestData.Product("Vase", price: 100m, stock: 10);
            db.Products.Add(product);
            await db.SaveChangesAsync();
            return product.Id;
        });
        await _factory.CreateUserAsync("admin@example.com", AppRoles.Admin);
        await _factory.CreateUserAsync("carol@example.com", AppRoles.Customer);
        var admin = await _factory.SignInAsync("admin@example.com");
        var carol = await _factory.SignInAsync("carol@example.com");
        (await carol.PostAsJsonAsync("/api/cart/items", new { productId, quantity = 2 })).EnsureSuccessStatusCode();
        var placed = await carol.PostAsJsonAsync("/api/checkout", new
        {
            address = new { fullName = "Carol C", phoneNumber = "+201000000001", countryCode = "EG", city = "Giza", streetAddress = "2 Pyramid Rd" },
            paymentMethod = "CashOnDelivery",
            checkoutId = Guid.NewGuid(),
        });
        var order = (await placed.Content.ReadFromJsonAsync<OrderDetailsResponse>(Json))!;

        Assert.Equal(HttpStatusCode.Forbidden, (await carol.GetAsync("/api/admin/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await carol.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status = "Delivered" })).StatusCode);

        var list = await admin.GetFromJsonAsync<List<OrderSummaryResponse>>("/api/admin/orders", Json);
        Assert.Contains(list!, item => item.Id == order.Id && item.Customer!.Email == "carol@example.com");
        var updated = await admin.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status = "Preparing" });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var invalid = await admin.PutAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status = "Delivered" });
        Assert.Equal(HttpStatusCode.Conflict, invalid.StatusCode);

        // The customer's tracker sees the admin's update.
        var tracked = await carol.GetFromJsonAsync<OrderDetailsResponse>($"/api/orders/{order.Id}", Json);
        Assert.Equal(OrderStatus.Preparing, tracked!.OrderStatus);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/admin/stats")).StatusCode);
    }

    private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public void Dispose() => _factory.Dispose();
}
