using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RushOrder.Domain.Entities;

namespace RushOrder.Infrastructure.Persistence.Configurations;

public sealed class TableServiceRequestConfiguration : IEntityTypeConfiguration<TableServiceRequest>
{
    public void Configure(EntityTypeBuilder<TableServiceRequest> builder)
    {
        builder.ToTable("table_service_requests");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Ignore(r => r.IsOpen);

        builder.HasOne<Table>()
            .WithMany()
            .HasForeignKey(r => r.TableId)
            .OnDelete(DeleteBehavior.Cascade);

        // At most one open request of each type per table. The handler returns the open one
        // instead of creating another; this index holds the rule if two guests tap at once.
        builder.HasIndex(r => new { r.TableId, r.Type })
            .IsUnique()
            .HasFilter("\"Status\" <> 'Resolved'")
            .HasDatabaseName("IX_table_service_requests_open_per_table");

        builder.HasIndex(r => new { r.TenantId, r.RestaurantId, r.Status });
    }
}
