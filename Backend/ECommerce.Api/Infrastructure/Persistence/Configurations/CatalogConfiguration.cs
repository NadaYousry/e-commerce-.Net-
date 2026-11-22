using ECommerce.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ECommerce.Api.Infrastructure.Persistence.Configurations;

// How catalogue entities map to tables. ECommerceDbContext picks up every IEntityTypeConfiguration in this
// folder automatically (ApplyConfigurationsFromAssembly), so adding an entity means adding a class here.

internal sealed class UserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> entity)
    {
        entity.Property(user => user.DisplayName).HasMaxLength(120).IsRequired();
        entity.HasIndex(user => user.NormalizedEmail).IsUnique().HasDatabaseName("EmailIndex");
        entity.HasMany(user => user.Orders)
            .WithOne(order => order.User)
            .HasForeignKey(order => order.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> entity)
    {
        // NOCASE makes the unique index treat "Bags" and "bags" as the same name.
        entity.Property(category => category.Name).HasMaxLength(100).UseCollation("NOCASE").IsRequired();
        entity.Property(category => category.Description).HasMaxLength(500);
        entity.HasIndex(category => category.Name).IsUnique();
        entity.HasData(new { Id = Category.GeneralCategoryId, Name = "General", Description = (string?)null });
    }
}

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> entity)
    {
        entity.Property(product => product.Name).HasMaxLength(200).IsRequired();
        entity.Property(product => product.Description).HasMaxLength(2000).IsRequired();
        entity.Property(product => product.Price).HasPrecision(18, 2);
        entity.Property(product => product.DiscountPercent).HasPrecision(5, 2);
        entity.Property(product => product.DiscountAmount).HasPrecision(18, 2);
        // SQLite stores decimal as TEXT, which can't be compared or sorted numerically.
        // FinalPrice is stored as whole piastres (INTEGER) so price filters and sorting run exactly in SQL.
        entity.Property(product => product.FinalPrice).HasConversion(
            value => (long)Math.Round(value * 100m, MidpointRounding.AwayFromZero),
            value => value / 100m);
        entity.Property(product => product.CurrencyCode).HasMaxLength(3).HasDefaultValue("EGP").IsRequired();
        entity.HasIndex(product => product.Name);
        entity.HasIndex(product => product.FinalPrice);
        entity.HasIndex(product => product.IsActive);
        entity.HasOne(product => product.Category)
            .WithMany(category => category.Products)
            .HasForeignKey(product => product.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductImageConfiguration : IEntityTypeConfiguration<ProductImage>
{
    public void Configure(EntityTypeBuilder<ProductImage> entity)
    {
        entity.Property(image => image.Url).HasMaxLength(2048).IsRequired();
        entity.Property(image => image.StorageKey).HasMaxLength(260);
        entity.HasOne(image => image.Product)
            .WithMany(product => product.Images)
            .HasForeignKey(image => image.ProductId)
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasIndex(image => new { image.ProductId, image.SortOrder });
        // At most one primary image per product, enforced by the database itself.
        entity.HasIndex(image => image.ProductId, "IX_ProductImages_ProductId_Primary")
            .IsUnique()
            .HasFilter("\"IsPrimary\" = 1");
    }
}

internal sealed class TemporaryUploadConfiguration : IEntityTypeConfiguration<TemporaryUpload>
{
    public void Configure(EntityTypeBuilder<TemporaryUpload> entity)
    {
        entity.Property(upload => upload.StorageKey).HasMaxLength(260).IsRequired();
        entity.Property(upload => upload.ContentType).HasMaxLength(50).IsRequired();
        entity.Property(upload => upload.OriginalFileName).HasMaxLength(120).IsRequired();
        // Stored as a number so "ExpiresAtUtc < now" runs in SQL (see SqliteConversions).
        entity.Property(upload => upload.ExpiresAtUtc).HasConversion(SqliteConversions.ComparableDateTimeOffset);
        entity.HasIndex(upload => upload.ExpiresAtUtc);
        entity.HasIndex(upload => upload.UploadedByUserId);
        entity.HasOne(upload => upload.UploadedBy)
            .WithMany()
            .HasForeignKey(upload => upload.UploadedByUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
