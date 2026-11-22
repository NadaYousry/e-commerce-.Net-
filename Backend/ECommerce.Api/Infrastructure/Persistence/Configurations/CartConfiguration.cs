using ECommerce.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ECommerce.Api.Infrastructure.Persistence.Configurations;

/// <summary>Value converters needed because of SQLite's limited types.</summary>
internal static class SqliteConversions
{
    /// <summary>
    /// SQLite stores DateTimeOffset as text and can't compare it in SQL. Stored as a 64-bit number instead, so
    /// queries like "UpdatedAtUtc &lt; cutoff" (used by the cleanup jobs) run in the database.
    /// </summary>
    public static readonly DateTimeOffsetToBinaryConverter ComparableDateTimeOffset = new();
}

internal sealed class CartConfiguration : IEntityTypeConfiguration<Cart>
{
    public void Configure(EntityTypeBuilder<Cart> entity)
    {
        entity.ToTable(table => table.HasCheckConstraint(
            "CK_Carts_ExactlyOneOwner",
            "(\"UserId\" IS NULL) <> (\"GuestTokenHash\" IS NULL)"));
        entity.Property(cart => cart.GuestTokenHash).HasMaxLength(64);
        entity.Property(cart => cart.UpdatedAtUtc).HasConversion(SqliteConversions.ComparableDateTimeOffset);
        entity.HasIndex(cart => cart.UserId).IsUnique().HasFilter("\"UserId\" IS NOT NULL");
        entity.HasIndex(cart => cart.GuestTokenHash).IsUnique().HasFilter("\"GuestTokenHash\" IS NOT NULL");
        entity.HasIndex(cart => cart.UpdatedAtUtc);
        entity.HasOne(cart => cart.User)
            .WithMany()
            .HasForeignKey(cart => cart.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CartItemConfiguration : IEntityTypeConfiguration<CartItem>
{
    public void Configure(EntityTypeBuilder<CartItem> entity)
    {
        entity.HasOne(item => item.Cart)
            .WithMany(cart => cart.Items)
            .HasForeignKey(item => item.CartId)
            .OnDelete(DeleteBehavior.Cascade);
        // Deleting a product (only possible if it was never ordered) also removes it from carts.
        entity.HasOne(item => item.Product)
            .WithMany()
            .HasForeignKey(item => item.ProductId)
            .OnDelete(DeleteBehavior.Cascade);
        // One row per product per cart: adding the same product again increases the quantity.
        entity.HasIndex(item => new { item.CartId, item.ProductId }).IsUnique();
    }
}
