using ECommerce.Api.Domain;
using ECommerce.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ECommerce.Api.Data;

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

        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(user => user.DisplayName).HasMaxLength(120).IsRequired();            entity.HasIndex(user => user.NormalizedEmail)
                .IsUnique()
                .HasDatabaseName("EmailIndex");
            entity.HasMany(user => user.Orders)
                .WithOne(order => order.User)
                .HasForeignKey(order => order.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Category>(entity =>
        {
            // NOCASE makes the unique index treat "Bags" and "bags" as the same name.
            entity.Property(category => category.Name).HasMaxLength(100).UseCollation("NOCASE").IsRequired();
            entity.Property(category => category.Description).HasMaxLength(500);
            entity.HasIndex(category => category.Name).IsUnique();
            entity.HasData(new { Id = Category.GeneralCategoryId, Name = "General", Description = (string?)null });
        });

        builder.Entity<Product>(entity =>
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
        });

        builder.Entity<ProductImage>(entity =>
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
        });

        builder.Entity<Order>(entity =>
        {
            entity.Property(order => order.OrderStatus).HasConversion<string>().HasMaxLength(32);
            entity.Property(order => order.PaymentMethod).HasConversion<string>().HasMaxLength(32);
            entity.Property(order => order.PaymentStatus).HasConversion<string>().HasMaxLength(32).HasDefaultValue(PaymentStatus.Pending);
            // One order per checkout attempt of a customer: the database itself rejects a duplicate.
            entity.HasIndex(order => new { order.UserId, order.CheckoutId }).IsUnique().HasFilter("\"CheckoutId\" IS NOT NULL");
            entity.Property(order => order.CurrencyCode).HasMaxLength(3).HasDefaultValue("EGP").IsRequired();
            entity.Property(order => order.Subtotal).HasPrecision(18, 2);
            entity.Property(order => order.DiscountTotal).HasPrecision(18, 2);
            entity.Property(order => order.DeliveryFee).HasPrecision(18, 2);
            entity.Property(order => order.Total).HasPrecision(18, 2);
            entity.HasIndex(order => order.OrderStatus);
            entity.Property(order => order.FullName).HasMaxLength(160).IsRequired();
            entity.Property(order => order.PhoneNumber).HasMaxLength(40).IsRequired();
            entity.Property(order => order.Country).HasMaxLength(100).IsRequired();
            entity.Property(order => order.CountryCode).HasMaxLength(2);
            entity.Property(order => order.City).HasMaxLength(100).IsRequired();
            entity.Property(order => order.StreetAddress).HasMaxLength(300).IsRequired();
            entity.Property(order => order.BuildingApartmentDetails).HasMaxLength(200);
            entity.HasIndex(order => new { order.UserId, order.CreatedAtUtc });
        });

        builder.Entity<OrderItem>(entity =>
        {
            entity.Property(item => item.ProductName).HasMaxLength(200).IsRequired();
            entity.Property(item => item.OriginalUnitPrice).HasPrecision(18, 2);
            entity.Property(item => item.UnitPrice).HasPrecision(18, 2);
            entity.Property(item => item.LineTotal).HasPrecision(18, 2);
            entity.HasOne(item => item.Product)
                .WithMany(product => product.OrderItems)
                .HasForeignKey(item => item.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Payment>(entity =>
        {
            entity.Property(payment => payment.PaymentMethod).HasConversion<string>().HasMaxLength(32);
            entity.Property(payment => payment.PaymentStatus).HasConversion<string>().HasMaxLength(32);
            entity.Property(payment => payment.Amount).HasPrecision(18, 2);
            entity.Property(payment => payment.CurrencyCode).HasMaxLength(3).HasDefaultValue("EGP").IsRequired();
            entity.Property(payment => payment.CardLast4).HasMaxLength(4);
            entity.Property(payment => payment.FailureReason).HasMaxLength(300);
            entity.Property(payment => payment.GatewayReference).HasMaxLength(64);
            entity.HasOne(payment => payment.Order)
                .WithMany(order => order.Payments)
                .HasForeignKey(payment => payment.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(payment => payment.OrderId);
            // The database itself guarantees an order can never be paid twice.
            entity.HasIndex(payment => payment.OrderId, "IX_Payments_OrderId_Succeeded")
                .IsUnique()
                .HasFilter("\"PaymentStatus\" = 'Succeeded'");
            // At most one attempt in progress per order, so two "Pay" requests can't charge the card twice.
            entity.HasIndex(payment => payment.OrderId, "IX_Payments_OrderId_Pending")
                .IsUnique()
                .HasFilter("\"PaymentStatus\" = 'Pending'");
        });

        builder.Entity<OrderStatusHistory>(entity =>
        {
            entity.Property(history => history.Status).HasConversion<string>().HasMaxLength(32);
            entity.HasOne(history => history.Order)
                .WithMany(order => order.StatusHistory)
                .HasForeignKey(history => history.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(history => history.OrderId);
        });

        builder.Entity<DeliveryCountry>(entity =>
        {
            entity.HasKey(country => country.CountryCode);
            entity.Property(country => country.CountryCode).HasMaxLength(2);
            entity.Property(country => country.Name).HasMaxLength(100).IsRequired();
            entity.Property(country => country.Fee).HasPrecision(18, 2);
            entity.Property(country => country.FreeDeliveryThreshold).HasPrecision(18, 2);
            entity.Property(country => country.DeliveryEstimate).HasMaxLength(60);
            entity.HasData(DeliveryCountry.Seed);
        });

        builder.Entity<EmailOutboxMessage>(entity =>
        {
            entity.ToTable("EmailOutbox");
            entity.Property(message => message.Type).HasMaxLength(50).IsRequired();
            entity.Property(message => message.DeduplicationKey).HasMaxLength(120).IsRequired();
            entity.Property(message => message.ToAddress).HasMaxLength(256).IsRequired();
            entity.Property(message => message.ToName).HasMaxLength(160);
            entity.Property(message => message.Subject).HasMaxLength(200).IsRequired();
            entity.Property(message => message.Status).HasConversion<string>().HasMaxLength(16);
            entity.Property(message => message.LastError).HasMaxLength(1000);
            entity.Property(message => message.NextAttemptAtUtc).HasConversion(new DateTimeOffsetToBinaryConverter());
            // The same event can never queue two emails.
            entity.HasIndex(message => message.DeduplicationKey).IsUnique();
            entity.HasIndex(message => new { message.Status, message.NextAttemptAtUtc });
        });

        builder.Entity<TemporaryUpload>(entity =>
        {
            entity.Property(upload => upload.StorageKey).HasMaxLength(260).IsRequired();
            entity.Property(upload => upload.ContentType).HasMaxLength(50).IsRequired();
            entity.Property(upload => upload.OriginalFileName).HasMaxLength(120).IsRequired();
            // Stored as a number so "ExpiresAtUtc < now" runs in SQL (see Carts.UpdatedAtUtc).
            entity.Property(upload => upload.ExpiresAtUtc).HasConversion(new DateTimeOffsetToBinaryConverter());
            entity.HasIndex(upload => upload.ExpiresAtUtc);
            entity.HasIndex(upload => upload.UploadedByUserId);
            entity.HasOne(upload => upload.UploadedBy)
                .WithMany()
                .HasForeignKey(upload => upload.UploadedByUserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Cart>(entity =>
        {
            entity.ToTable(table => table.HasCheckConstraint(
                "CK_Carts_ExactlyOneOwner",
                "(\"UserId\" IS NULL) <> (\"GuestTokenHash\" IS NULL)"));
            entity.Property(cart => cart.GuestTokenHash).HasMaxLength(64);
            // SQLite can't compare DateTimeOffset values stored as text. Stored as a 64-bit number instead,
            // so the cleanup job can run "UpdatedAtUtc < cutoff" in SQL.
            entity.Property(cart => cart.UpdatedAtUtc).HasConversion(new DateTimeOffsetToBinaryConverter());
            entity.HasIndex(cart => cart.UserId).IsUnique().HasFilter("\"UserId\" IS NOT NULL");
            entity.HasIndex(cart => cart.GuestTokenHash).IsUnique().HasFilter("\"GuestTokenHash\" IS NOT NULL");
            entity.HasIndex(cart => cart.UpdatedAtUtc);
            entity.HasOne(cart => cart.User)
                .WithMany()
                .HasForeignKey(cart => cart.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CartItem>(entity =>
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
        });
    }
}