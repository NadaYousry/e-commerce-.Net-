using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Admin;
using ECommerce.Api.Features.Auth;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Tests;

/// <summary>
/// Staff created by an admin get an invitation email with a set-password link. Signing in with the temporary
/// password works, but nothing else does until the password is changed.
/// </summary>
public sealed class StaffInvitationTests : IDisposable
{
    private const string TemporaryPassword = "Temp-Pass1!";
    private const string NewPassword = "My-Own-Pass2!";
    private readonly ApiFactory _factory = new();

    [Fact]
    public async Task CreatingStaff_QueuesAnInvitationWithASetPasswordLink()
    {
        var admin = await AdminAsync();

        var created = await CreateEditorAsync(admin);

        Assert.True(created.InvitationPending);
        var email = Assert.Single(await OutboxAsync(), m => m.Type == "StaffInvitation");
        Assert.Equal("ed@example.com", email.ToAddress);
        Assert.Contains("as an editor", email.HtmlBody);
        Assert.Contains($"http://localhost:5173/set-password?user={created.Id}&amp;token=", email.HtmlBody);
        Assert.DoesNotContain(TemporaryPassword, email.HtmlBody); // the admin's password is never emailed
    }

    [Fact]
    public async Task FailedCreation_QueuesNoInvitation()
    {
        var admin = await AdminAsync();

        var response = await admin.PostAsJsonAsync("/api/admin/users", new { displayName = "Ed", email = "ed@example.com", password = "weak", role = "Editor" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task TemporaryPassword_SignsIn_ButOnlyChangingThePasswordIsAllowed()
    {
        var admin = await AdminAsync();
        await CreateEditorAsync(admin);

        var (client, auth) = await LoginAsync("ed@example.com", TemporaryPassword);

        Assert.True(auth.MustChangePassword);
        Assert.Equal([AppRoles.Editor], auth.Roles);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/stats/catalog")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/cart")).StatusCode);
    }

    [Fact]
    public async Task ChangingTheTemporaryPassword_UnlocksTheDashboard_AndRetiresTheOldToken()
    {
        var admin = await AdminAsync();
        await CreateEditorAsync(admin);
        var (restricted, _) = await LoginAsync("ed@example.com", TemporaryPassword);

        var wrongCurrent = await restricted.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = "Nope-123!", newPassword = NewPassword });
        var sameAsBefore = await restricted.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = TemporaryPassword, newPassword = TemporaryPassword });
        Assert.Equal(HttpStatusCode.BadRequest, wrongCurrent.StatusCode);
        Assert.Contains("CurrentPassword", await wrongCurrent.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, sameAsBefore.StatusCode);

        var changed = await restricted.PostAsJsonAsync("/api/auth/change-password", new { currentPassword = TemporaryPassword, newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var auth = (await changed.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.False(auth.MustChangePassword);
        Assert.Equal(HttpStatusCode.OK, (await WithToken(auth.Token).GetAsync("/api/admin/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await restricted.GetAsync("/api/admin/products")).StatusCode);
        Assert.False((await AdminUserAsync(admin)).InvitationPending);
    }

    [Fact]
    public async Task InvitationLink_SetsThePassword_SignsIn_AndWorksOnlyOnce()
    {
        var admin = await AdminAsync();
        await CreateEditorAsync(admin);
        var (userId, token) = await InvitationLinkAsync();

        var accepted = await _factory.CreateClient().PostAsJsonAsync("/api/auth/accept-invitation", new { userId, token, newPassword = NewPassword });

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var auth = (await accepted.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.False(auth.MustChangePassword);
        Assert.Equal(HttpStatusCode.OK, (await WithToken(auth.Token).GetAsync("/api/admin/products")).StatusCode);

        var reused = await _factory.CreateClient().PostAsJsonAsync("/api/auth/accept-invitation", new { userId, token, newPassword = "Another-Pass3!" });
        Assert.Equal(HttpStatusCode.BadRequest, reused.StatusCode);
        var temporaryLogin = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { email = "ed@example.com", password = TemporaryPassword });
        Assert.Equal(HttpStatusCode.Unauthorized, temporaryLogin.StatusCode);
        await LoginAsync("ed@example.com", NewPassword);
    }

    [Fact]
    public async Task InvitationLink_RejectsATamperedToken_AndWeakPasswords()
    {
        var admin = await AdminAsync();
        await CreateEditorAsync(admin);
        var (userId, token) = await InvitationLinkAsync();
        var client = _factory.CreateClient();

        var tampered = await client.PostAsJsonAsync("/api/auth/accept-invitation", new { userId, token = token + "x", newPassword = NewPassword });
        var weak = await client.PostAsJsonAsync("/api/auth/accept-invitation", new { userId, token, newPassword = "alllowercase" });

        Assert.Equal(HttpStatusCode.BadRequest, tampered.StatusCode);
        Assert.Contains("Token", await tampered.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.Contains("NewPassword", await weak.Content.ReadAsStringAsync());
        // The real link still works after those failures.
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/accept-invitation", new { userId, token, newPassword = NewPassword })).StatusCode);
    }

    [Fact]
    public async Task ResendingTheInvitation_RetiresTheOldLink()
    {
        var admin = await AdminAsync();
        var created = await CreateEditorAsync(admin);
        var (userId, oldToken) = await InvitationLinkAsync();

        var resent = await admin.PostAsync($"/api/admin/users/{created.Id}/invitation", null);

        Assert.Equal(HttpStatusCode.OK, resent.StatusCode);
        Assert.Equal(2, (await OutboxAsync()).Count(m => m.Type == "StaffInvitation"));
        var (_, newToken) = await InvitationLinkAsync();
        var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/accept-invitation", new { userId, token = oldToken, newPassword = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/accept-invitation", new { userId, token = newToken, newPassword = NewPassword })).StatusCode);

        // Nothing left to resend once the password is set.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsync($"/api/admin/users/{created.Id}/invitation", null)).StatusCode);
    }

    [Fact]
    public async Task ExistingAndSelfRegisteredUsers_AreNeverAskedToChangeTheirPassword()
    {
        var register = await _factory.CreateClient().PostAsJsonAsync("/api/auth/register", new { displayName = "Shopper", email = "shop@example.com", password = "Password123!" });
        await _factory.CreateUserAsync("admin@example.com", AppRoles.Admin);
        var login = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { email = "admin@example.com", password = "Password123!" });

        Assert.False((await register.Content.ReadFromJsonAsync<AuthResponse>())!.MustChangePassword);
        Assert.False((await login.Content.ReadFromJsonAsync<AuthResponse>())!.MustChangePassword);
    }

    private async Task<HttpClient> AdminAsync()
    {
        await _factory.CreateUserAsync("admin@example.com", AppRoles.Admin);
        return await _factory.SignInAsync("admin@example.com");
    }

    private static async Task<AdminUserResponse> CreateEditorAsync(HttpClient admin)
    {
        var response = await admin.PostAsJsonAsync("/api/admin/users", new { displayName = "Ed", email = "ed@example.com", password = TemporaryPassword, role = "Editor" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AdminUserResponse>())!;
    }

    private static async Task<AdminUserResponse> AdminUserAsync(HttpClient admin) =>
        (await admin.GetFromJsonAsync<List<AdminUserResponse>>("/api/admin/users?search=ed@example.com"))!.Single();

    private async Task<(HttpClient Client, AuthResponse Auth)> LoginAsync(string email, string password)
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        return (WithToken(auth.Token), auth);
    }

    private HttpClient WithToken(string token)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>The user id and token from the newest invitation email's link, as the frontend would read them.</summary>
    private async Task<(Guid UserId, string Token)> InvitationLinkAsync()
    {
        var email = (await OutboxAsync()).Where(m => m.Type == "StaffInvitation").OrderBy(m => m.Id).Last();
        var match = Regex.Match(email.HtmlBody, "set-password\\?user=(?<user>[0-9a-f-]+)&amp;token=(?<token>[^\"]+)\"");
        Assert.True(match.Success);
        return (Guid.Parse(match.Groups["user"].Value), Uri.UnescapeDataString(WebUtility.HtmlDecode(match.Groups["token"].Value)));
    }

    private Task<List<EmailOutboxMessage>> OutboxAsync() =>
        _factory.WithDbAsync(db => db.EmailOutbox.AsNoTracking().ToListAsync());

    public void Dispose() => _factory.Dispose();
}
