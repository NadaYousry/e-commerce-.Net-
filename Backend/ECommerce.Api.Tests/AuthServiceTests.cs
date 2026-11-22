using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Auth;
using ECommerce.Api.Features.Carts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Tests;

public sealed class AuthServiceTests : IdentityTestBase
{
    private AuthService Service => new(UserManager, CreateTokenService(), Db, TestCheckout.CartService(Db), TestCheckout.Emails(Db), NullLogger<AuthService>.Instance);

    [Fact]
    public async Task RegisterAsync_CreatesCustomerAndReturnsToken()
    {
        var result = await Service.RegisterAsync(new RegisterRequest
        {
            DisplayName = "Alice",
            Email = "alice@example.com",
            Password = "Password123!",
        });

        Assert.NotNull(result);
        Assert.False(string.IsNullOrWhiteSpace(result.Token));
        Assert.Equal("alice@example.com", result.Email);
        Assert.Equal([AppRoles.Customer], result.Roles);
        var user = await Db.Users.SingleAsync(user => user.Email == "alice@example.com");
        Assert.True(await UserManager.IsInRoleAsync(user, AppRoles.Customer));
    }

    [Fact]
    public async Task LoginAsync_ReturnsToken_ForValidCredentials()
    {
        await CreateUserAsync("bob@example.com");

        var result = await Service.LoginAsync(new LoginRequest { Email = "bob@example.com", Password = Password });

        Assert.NotNull(result);
        Assert.False(string.IsNullOrWhiteSpace(result.Token));
        Assert.Equal("bob", result.DisplayName);
    }

    [Fact]
    public async Task LoginAsync_RejectsWrongPasswordAndUnknownEmail_WithTheSameMessage()
    {
        await CreateUserAsync("bob@example.com");

        var wrongPassword = await Assert.ThrowsAsync<UnauthenticatedException>(() => Service.LoginAsync(new LoginRequest { Email = "bob@example.com", Password = "Wrong123!" }));
        var unknownEmail = await Assert.ThrowsAsync<UnauthenticatedException>(() => Service.LoginAsync(new LoginRequest { Email = "nobody@example.com", Password = "Wrong123!" }));

        Assert.Equal(wrongPassword.Message, unknownEmail.Message);
    }

    [Fact]
    public async Task LoginAsync_LocksTheAccount_AfterRepeatedWrongPasswords()
    {
        await CreateUserAsync("guess@example.com");
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await Assert.ThrowsAsync<UnauthenticatedException>(() => Service.LoginAsync(new LoginRequest { Email = "guess@example.com", Password = "Wrong123!" }));
        }

        // Even the right password is refused while the account is locked.
        var locked = await Assert.ThrowsAsync<ForbiddenException>(() => Service.LoginAsync(new LoginRequest { Email = "guess@example.com", Password = Password }));
        Assert.Contains("Too many failed sign-in attempts", locked.Message);
    }

    [Fact]
    public async Task LoginAsync_RejectsDeactivatedAccount()
    {
        await CreateUserAsync("gone@example.com", isActive: false);

        await Assert.ThrowsAsync<ForbiddenException>(() => Service.LoginAsync(new LoginRequest { Email = "gone@example.com", Password = Password }));
    }

    [Fact]
    public async Task RegisterAsync_ThrowsEmailError_WhenEmailAlreadyExists()
    {
        await Service.RegisterAsync(new RegisterRequest { DisplayName = "Carol", Email = "carol@example.com", Password = "Password123!" });

        var exception = await Assert.ThrowsAsync<RequestValidationException>(() => Service.RegisterAsync(new RegisterRequest
        {
            DisplayName = "Carol Again",
            Email = "carol@example.com",
            Password = "Password123!",
        }));

        Assert.True(exception.Errors.ContainsKey("Email"));
    }

    [Fact]
    public async Task RegisterAsync_ThrowsPasswordErrors_WhenPasswordIsWeak()
    {
        var exception = await Assert.ThrowsAsync<RequestValidationException>(() => Service.RegisterAsync(new RegisterRequest
        {
            DisplayName = "Dave",
            Email = "dave@example.com",
            Password = "password",
        }));

        Assert.True(exception.Errors.ContainsKey("Password"));
        Assert.False(await Db.Users.AnyAsync(user => user.Email == "dave@example.com"));
    }

    [Fact]
    public async Task LoginAsync_ReturnsAdminRole_ForAdminUser()
    {
        await CreateUserAsync("admin@example.com", AppRoles.Admin);

        var result = await Service.LoginAsync(new LoginRequest { Email = "admin@example.com", Password = Password });

        Assert.NotNull(result);
        Assert.Contains(AppRoles.Admin, result.Roles);
    }

    [Theory]
    [InlineData("")]
    [InlineData("too-short-key")]
    public void JwtSigningKey_ShorterThan32Bytes_IsRejected_InsteadOfPadded(string key)
    {
        var error = Assert.Throws<InvalidOperationException>(() => new JwtSettings { Key = key }.GetSigningKey());

        Assert.Contains("at least 32 bytes", error.Message);
    }

    private static JwtTokenService CreateTokenService() => new(Options.Create(new JwtSettings
    {
        Key = "this-is-a-very-secure-key-1234567890",
        Issuer = "ECommerce.Api",
        Audience = "ECommerce.Api.Users",
        ExpiryHours = 1,
    }));
}
