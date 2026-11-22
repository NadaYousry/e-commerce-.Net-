using ECommerce.Api.Domain;
using ECommerce.Api.Infrastructure.FileStorage;
using ECommerce.Api.Infrastructure.Persistence;
using ECommerce.Api.Infrastructure.Persistence.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.FileProviders;

namespace ECommerce.Api.Extensions;

public static class WebApplicationExtensions
{
    /// <summary>
    /// Serves product images, e.g. GET /uploads/products/3f2a....jpg. Only the products folder is public:
    /// temporary uploads (uploads/temp) are never reachable by URL.
    /// </summary>
    public static WebApplication UseProductImages(this WebApplication app)
    {
        var options = app.Configuration.GetSection("FileStorage").Get<FileStorageOptions>() ?? new FileStorageOptions();
        var productImagesRoot = Path.Combine(options.ResolveRootPath(app.Environment.ContentRootPath), StorageFolders.Products);
        Directory.CreateDirectory(productImagesRoot);
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(productImagesRoot),
            RequestPath = $"{options.RequestPath.TrimEnd('/')}/{StorageFolders.Products}",
        });
        return app;
    }

    /// <summary>Roles in every environment (registration assigns "Customer"); sample data and an admin in Development.</summary>
    public static async Task SeedDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        await RoleSeeder.SeedAsync(roleManager);

        if (app.Environment.IsDevelopment())
        {
            await DevelopmentProductSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<ECommerceDbContext>());
            await DevelopmentAdminSeeder.SeedAsync(roleManager, scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(), app.Configuration);
        }
    }
}
