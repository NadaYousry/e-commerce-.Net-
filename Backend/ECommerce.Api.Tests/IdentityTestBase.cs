using ECommerce.Api.Domain;
using ECommerce.Api.Infrastructure.Persistence;
using ECommerce.Api.Infrastructure.Persistence.Seeding;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ECommerce.Api.Tests;

/// <summary>Real UserManager/RoleManager on an in-memory SQLite database, with the app's roles created.</summary>
public abstract class IdentityTestBase : SqliteTestBase
{
    protected const string Password = "Password123!";
    private readonly ServiceProvider _services;

    protected IdentityTestBase()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ECommerceDbContext>(options => options.UseSqlite(Connection));
        services.AddIdentityCore<ApplicationUser>(options => options.User.RequireUniqueEmail = true)
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<ECommerceDbContext>()
            .AddDefaultTokenProviders();
        services.AddDataProtection(); // signs the invitation (password-reset) tokens
        _services = services.BuildServiceProvider();
        Db.Database.EnsureCreated();
        RoleSeeder.SeedAsync(RoleManager).GetAwaiter().GetResult();
    }

    protected ECommerceDbContext Db => _services.GetRequiredService<ECommerceDbContext>();
    protected UserManager<ApplicationUser> UserManager => _services.GetRequiredService<UserManager<ApplicationUser>>();
    protected RoleManager<IdentityRole<Guid>> RoleManager => _services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

    protected async Task<ApplicationUser> CreateUserAsync(string email, string role = AppRoles.Customer, bool isActive = true)
    {
        var user = new ApplicationUser { DisplayName = email.Split('@')[0], Email = email, UserName = email, IsActive = isActive };
        Assert.True((await UserManager.CreateAsync(user, Password)).Succeeded);
        Assert.True((await UserManager.AddToRoleAsync(user, role)).Succeeded);
        return user;
    }

    public override void Dispose()
    {
        _services.Dispose();
        base.Dispose();
    }
}
