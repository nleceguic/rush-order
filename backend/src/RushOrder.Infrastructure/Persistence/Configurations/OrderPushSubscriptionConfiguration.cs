using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RushOrder.Domain.Entities;

namespace RushOrder.Infrastructure.Persistence.Configurations;

public sealed class OrderPushSubscriptionConfiguration : IEntityTypeConfiguration<OrderPushSubscription>
{
    public void Configure(EntityTypeBuilder<OrderPushSubscription> builder)
    {
        builder.ToTable("order_push_subscriptions");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();

        builder.Property(s => s.Endpoint).HasMaxLength(OrderPushSubscription.MaxEndpointLength).IsRequired();
        builder.Property(s => s.P256dh).HasMaxLength(OrderPushSubscription.MaxKeyLength).IsRequired();
        builder.Property(s => s.Auth).HasMaxLength(OrderPushSubscription.MaxKeyLength).IsRequired();
        builder.Property(s => s.Language).HasMaxLength(5).IsRequired();

        builder.HasOne<Order>()
            .WithMany()
            .HasForeignKey(s => s.OrderId)
            .OnDelete(DeleteBehavior.Cascade);

        // One notification per browser and order, even if the switch is flipped twice at once.
        builder.HasIndex(s => new { s.OrderId, s.Endpoint }).IsUnique();
    }
}
