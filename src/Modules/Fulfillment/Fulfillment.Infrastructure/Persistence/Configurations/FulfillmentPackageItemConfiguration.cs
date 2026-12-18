using Fulfillment.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fulfillment.Infrastructure.Persistence.Configurations;

public sealed class FulfillmentPackageItemConfiguration
    : IEntityTypeConfiguration<FulfillmentPackageItem>
{
    public void Configure(EntityTypeBuilder<FulfillmentPackageItem> entity)
    {
        entity.ToTable("FulfillmentPackageItems", "Fulfillment");

        entity.HasKey(x => x.Id);

        entity.Property(x => x.FulfillmentPackageId).IsRequired();
        entity.Property(x => x.RequisitionItemId).IsRequired();
        entity.Property(x => x.InventoryItemId).IsRequired();

        entity.Property(x => x.QuantityPacked)
            .HasColumnType("decimal(18,4)")
            .IsRequired();

        entity.HasIndex(x => new { x.FulfillmentPackageId, x.RequisitionItemId })
            .IsUnique()
            .HasDatabaseName("UX_FulfillmentPackageItems_Package_RequisitionItem");
    }
}
