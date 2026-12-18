using Fulfillment.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fulfillment.Infrastructure.Persistence.Configurations;

public sealed class FulfillmentPickingRecordConfiguration
    : IEntityTypeConfiguration<FulfillmentPickingRecord>
{
    public void Configure(EntityTypeBuilder<FulfillmentPickingRecord> entity)
    {
        entity.ToTable("FulfillmentPickingRecords", "Fulfillment");

        entity.HasKey(x => x.Id);

        entity.Property(x => x.FulfillmentRecordId).IsRequired();
        entity.Property(x => x.RequisitionItemId).IsRequired();
        entity.Property(x => x.InventoryItemId).IsRequired();
        entity.Property(x => x.WarehouseId).IsRequired();
        entity.Property(x => x.StorageLocationId).IsRequired();

        entity.Property(x => x.QuantityPicked)
            .HasColumnType("decimal(18,4)")
            .IsRequired();

        entity.Property(x => x.PickedByEmployeeId).IsRequired();
        entity.Property(x => x.Remarks).HasMaxLength(500);
        entity.Property(x => x.PickedAtUtc).IsRequired();

        entity.HasIndex(x => new { x.FulfillmentRecordId, x.PickedAtUtc });
        entity.HasIndex(x => x.RequisitionItemId);
    }
}
