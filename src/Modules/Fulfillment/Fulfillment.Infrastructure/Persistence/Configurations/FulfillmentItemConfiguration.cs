using Fulfillment.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fulfillment.Infrastructure.Persistence.Configurations;

public sealed class FulfillmentItemConfiguration
    : IEntityTypeConfiguration<FulfillmentItem>
{
    public void Configure(EntityTypeBuilder<FulfillmentItem> entity)
    {
        entity.ToTable("FulfillmentItems", "Fulfillment");

        entity.HasKey(x => x.Id);

        entity.Property(x => x.RequisitionItemId).IsRequired();
        entity.Property(x => x.InventoryItemId).IsRequired();

        entity.Property(x => x.ApprovedQuantity)
            .HasColumnType("decimal(18,4)")
            .IsRequired();

        entity.Property(x => x.AllocatedQuantity)
            .HasColumnType("decimal(18,4)")
            .IsRequired();

        entity.Property(x => x.PreparedQuantity)
            .HasColumnType("decimal(18,4)")
            .IsRequired();

        entity.Property(x => x.PackedQuantity)
            .HasColumnType("decimal(18,4)")
            .IsRequired();

        entity.Property(x => x.IssuedQuantity)
            .HasColumnType("decimal(18,4)")
            .IsRequired();

        entity.Property(x => x.ReceivedQuantity)
            .HasColumnType("decimal(18,4)")
            .IsRequired();

        entity.Ignore(x => x.OutstandingQuantity);
        entity.Ignore(x => x.RemainingToAllocateQuantity);
        entity.Ignore(x => x.RemainingToPrepareQuantity);
        entity.Ignore(x => x.RemainingToPackQuantity);
        entity.Ignore(x => x.PreparedNotIssuedQuantity);
        entity.Ignore(x => x.PackedNotIssuedQuantity);
        entity.Ignore(x => x.OutstandingToReceiveQuantity);

        entity.HasIndex(x => new { x.FulfillmentRecordId, x.RequisitionItemId })
            .IsUnique()
            .HasDatabaseName("UX_FulfillmentItems_Record_RequisitionItem");

        entity.HasIndex(x => x.InventoryItemId);
    }
}
