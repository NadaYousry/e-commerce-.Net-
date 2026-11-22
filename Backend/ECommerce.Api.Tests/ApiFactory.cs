using System.Net.Http.Headers;
using System.Net.Http.Json;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Auth;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ECommerce.Api.Tests;

/// <summary>
/// Runs the real API in memory (routing, [Authorize], JWT validation, JSON options, exception handling)
/// against a private in-memory SQLite database.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly string _uploadsPath = Path.Combine(Path.GetTempPath(), "ecommerce-test-uploads", Guid.NewGuid().ToString("N"));

    public ApiFactory()
    {
        _connection.Open();
        // The schema must exist before the app starts, because Program.cs seeds roles on startup.
        using var db = new ECommerceDbContext(new DbContextOptionsBuilder<ECommerceDbContext>().UseSqlite(_connection).Options);
        db.Database.EnsureCreated();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("FileStorage:RootPath", _uploadsPath);
        builder.UseSetting("Payments:MockGatewayEnabled", "true");
        // The real app refuses to start without a signing key of at least 32 bytes.
        builder.UseSetting("JwtSettings:Key", "integration-tests-signing-key-0123456789");
        // No background jobs during tests: every test controls exactly what happens to the database.
        builder.UseSetting("Maintenance:Enabled", "false");
        // Emails are queued in the outbox as usual, but the worker never tries to reach a mail server.
        builder.UseSetting("Email:Enabled", "false");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<ECommerceDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<ECommerceDbContext>>();
            services.AddDbContext<ECommerceDbContext>(options => options.UseSqlite(_connection));
        });
    }

    public async Task<ApplicationUser> CreateUserAsync(string email, string role, string password = "Password123!")
    {
        await using var scope = Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { DisplayName = email.Split('@')[0], Email = email, UserName = email };
        Assert.True((await userManager.CreateAsync(user, password)).Succeeded);
        Assert.True((await userManager.AddToRoleAsync(user, role)).Succeeded);
        return user;
    }

    public async Task<T> WithDbAsync<T>(Func<ECommerceDbContext, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<ECommerceDbContext>());
    }

    /// <summary>Signs in through the real login endpoint and returns a client that sends the token.</summary>
    public async Task<HttpClient> SignInAsync(string email, string password = "Password123!")
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
            if (Directory.Exists(_uploadsPath))
            {
                Directory.Delete(_uploadsPath, recursive: true);
            }
        }
    }
}
