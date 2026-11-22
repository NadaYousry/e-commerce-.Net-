using ECommerce.Api.Domain;
using Microsoft.AspNetCore.Identity;

namespace ECommerce.Api.Infrastructure.Persistence.Seeding;

/// <summary>Makes sure every application role exists in AspNetRoles. Safe to run on every startup.</summary>
public static class RoleSeeder
{
    public static async Task SeedAsync(RoleManager<IdentityRole<Guid>> roleManager)
    {
        foreach (var role in AppRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole<Guid>(role));
            }
        }
    }
}
