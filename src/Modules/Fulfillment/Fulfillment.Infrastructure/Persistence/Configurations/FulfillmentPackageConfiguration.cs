using Fulfillment.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fulfillment.Infrastructure.Persistence.Configurations;

public sealed class FulfillmentPackageConfiguration
    : IEntityTypeConfiguration<FulfillmentPackage>
{
    public void Configure(EntityTypeBuilder<FulfillmentPackage> entity)
    {
        entity.ToTable("FulfillmentPackages", "Fulfillment");

        entity.HasKey(x => x.Id);

        entity.Property(x => x.FulfillmentRecordId).IsRequired();
        entity.Property(x => x.RequestId).IsRequired();

        entity.Property(x => x.PackageNumber)
            .HasMaxLength(40)
            .IsRequired();

        entity.Property(x => x.PackedByEmployeeId).IsRequired();
        entity.Property(x => x.PackedAtUtc).IsRequired();
        entity.Property(x => x.Remarks).HasMaxLength(500);

        // One package per client request identifier prevents duplicate packing.
        entity.HasIndex(x => new { x.FulfillmentRecordId, x.RequestId })
            .IsUnique()
            .HasDatabaseName("UX_FulfillmentPackages_Record_RequestId");

        entity.HasMany(x => x.Items)
            .WithOne()
            .HasForeignKey(x => x.FulfillmentPackageId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Navigation(x => x.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
