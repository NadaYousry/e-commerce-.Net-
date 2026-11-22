using ECommerce.Api.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Infrastructure.Persistence;

/// <summary>
/// The database session. It also inherits the ASP.NET Identity tables (users, roles), so accounts and shop data
/// live in one SQLite database. Services use it directly: a DbContext already is a "unit of work" (it tracks changes
/// and saves them together) and each DbSet already is a "repository", so no extra repository layer is added.
/// Table mappings live in Configurations/, one class per entity.
/// </summary>
public sealed class ECommerceDbContext(
    DbContextOptions<ECommerceDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<OrderStatusHistory> OrderStatusHistory => Set<OrderStatusHistory>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<DeliveryCountry> DeliveryCountries => Set<DeliveryCountry>();
    public DbSet<TemporaryUpload> TemporaryUploads => Set<TemporaryUpload>();
    public DbSet<EmailOutboxMessage> EmailOutbox => Set<EmailOutboxMessage>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(ECommerceDbContext).Assembly);
    }
}
