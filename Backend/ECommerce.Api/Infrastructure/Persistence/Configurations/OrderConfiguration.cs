using ECommerce.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ECommerce.Api.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> entity)
    {
        // Enums are stored as text, so adding a value never changes the meaning of existing rows.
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
    }
}

internal sealed class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    public void Configure(EntityTypeBuilder<OrderItem> entity)
    {
        entity.Property(item => item.ProductName).HasMaxLength(200).IsRequired();
        entity.Property(item => item.OriginalUnitPrice).HasPrecision(18, 2);
        entity.Property(item => item.UnitPrice).HasPrecision(18, 2);
        entity.Property(item => item.LineTotal).HasPrecision(18, 2);
        entity.HasOne(item => item.Product)
            .WithMany(product => product.OrderItems)
            .HasForeignKey(item => item.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> entity)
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
    }
}

internal sealed class OrderStatusHistoryConfiguration : IEntityTypeConfiguration<OrderStatusHistory>
{
    public void Configure(EntityTypeBuilder<OrderStatusHistory> entity)
    {
        entity.Property(history => history.Status).HasConversion<string>().HasMaxLength(32);
        entity.HasOne(history => history.Order)
            .WithMany(order => order.StatusHistory)
            .HasForeignKey(history => history.OrderId)
            .OnDelete(DeleteBehavior.Cascade);
        entity.HasIndex(history => history.OrderId);
    }
}

internal sealed class DeliveryCountryConfiguration : IEntityTypeConfiguration<DeliveryCountry>
{
    public void Configure(EntityTypeBuilder<DeliveryCountry> entity)
    {
        entity.HasKey(country => country.CountryCode);
        entity.Property(country => country.CountryCode).HasMaxLength(2);
        entity.Property(country => country.Name).HasMaxLength(100).IsRequired();
        entity.Property(country => country.Fee).HasPrecision(18, 2);
        entity.Property(country => country.FreeDeliveryThreshold).HasPrecision(18, 2);
        entity.Property(country => country.DeliveryEstimate).HasMaxLength(60);
        entity.HasData(DeliveryCountry.Seed);
    }
}

internal sealed class EmailOutboxConfiguration : IEntityTypeConfiguration<EmailOutboxMessage>
{
    public void Configure(EntityTypeBuilder<EmailOutboxMessage> entity)
    {
        entity.ToTable("EmailOutbox");
        entity.Property(message => message.Type).HasMaxLength(50).IsRequired();
        entity.Property(message => message.DeduplicationKey).HasMaxLength(120).IsRequired();
        entity.Property(message => message.ToAddress).HasMaxLength(256).IsRequired();
        entity.Property(message => message.ToName).HasMaxLength(160);
        entity.Property(message => message.Subject).HasMaxLength(200).IsRequired();
        entity.Property(message => message.Status).HasConversion<string>().HasMaxLength(16);
        entity.Property(message => message.LastError).HasMaxLength(1000);
        entity.Property(message => message.NextAttemptAtUtc).HasConversion(SqliteConversions.ComparableDateTimeOffset);
        // The same event can never queue two emails.
        entity.HasIndex(message => message.DeduplicationKey).IsUnique();
        entity.HasIndex(message => new { message.Status, message.NextAttemptAtUtc });
    }
}
