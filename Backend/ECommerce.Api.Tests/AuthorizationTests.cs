using System.Net;
using System.Net.Http.Json;
using ECommerce.Api.Entities;
using ECommerce.Api.Services;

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
        var customer = await _factory.CreateUserAsync("customer@example.com", AppRoles.Customer);
        var admin = await _factory.SignInAsync("admin@example.com");
        var oldClient = await _factory.SignInAsync("customer@example.com");

        (await admin.PutAsJsonAsync($"/api/admin/users/{customer.Id}/role", new { role = "Admin" })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await oldClient.GetAsync("/api/orders")).StatusCode);
        var newClient = await _factory.SignInAsync("customer@example.com");
        Assert.Equal(HttpStatusCode.OK, (await newClient.GetAsync("/api/admin/users")).StatusCode);
    }

    [Fact]
    public async Task Admin_CannotChangeOwnRole_OverHttp()
    {
        var admin = await _factory.CreateUserAsync("admin@example.com", AppRoles.Admin);
        await _factory.CreateUserAsync("second.admin@example.com", AppRoles.Admin);
        var client = await _factory.SignInAsync("admin@example.com");

        var response = await client.PutAsJsonAsync($"/api/admin/users/{admin.Id}/role", new { role = "Customer" });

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

    public void Dispose() => _factory.Dispose();
}
