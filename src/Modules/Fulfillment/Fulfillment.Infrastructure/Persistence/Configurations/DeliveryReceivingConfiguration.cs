using Fulfillment.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fulfillment.Infrastructure.Persistence.Configurations;

public sealed class DeliveryReceiptConfiguration : IEntityTypeConfiguration<DeliveryReceipt>
{
    public void Configure(EntityTypeBuilder<DeliveryReceipt> entity)
    {
        entity.ToTable("DeliveryReceipts", "Fulfillment");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.HasIndex(x => new { x.DeliveryId, x.RequestId }).IsUnique();
        entity.HasIndex(x => x.RequisitionId);
        entity.Property(x => x.ReceiverName).HasMaxLength(302);
        entity.Property(x => x.ReceiverDepartment).HasMaxLength(200);
        entity.Property(x => x.PreviousStatus).HasMaxLength(24);
        entity.Property(x => x.NewStatus).HasMaxLength(24);
        entity.Property(x => x.Remarks).HasMaxLength(500);
        entity.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.DeliveryReceiptId);
    }
}

public sealed class DeliveryReceiptLineConfiguration : IEntityTypeConfiguration<DeliveryReceiptLine>
{
    public void Configure(EntityTypeBuilder<DeliveryReceiptLine> entity)
    {
        entity.ToTable("DeliveryReceiptLines", "Fulfillment");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.Property(x => x.QuantityReceived).HasPrecision(18, 4);
    }
}

public sealed class DeliveryReceivingExceptionConfiguration : IEntityTypeConfiguration<DeliveryReceivingException>
{
    public void Configure(EntityTypeBuilder<DeliveryReceivingException> entity)
    {
        entity.ToTable("DeliveryReceivingExceptions", "Fulfillment");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.HasIndex(x => new { x.DeliveryId, x.RequestId }).IsUnique();
        entity.HasIndex(x => x.RequisitionId);
        entity.Property(x => x.ExpectedQuantity).HasPrecision(18, 4);
        entity.Property(x => x.ReceivedQuantity).HasPrecision(18, 4);
        entity.Property(x => x.DiscrepancyQuantity).HasPrecision(18, 4);
        entity.Property(x => x.Description).HasMaxLength(500);
        entity.Property(x => x.ResolutionRemarks).HasMaxLength(500);
        entity.Property(x => x.ActionTaken).HasMaxLength(500);
    }
}

public sealed class DeliveryReceivingReturnConfiguration : IEntityTypeConfiguration<DeliveryReceivingReturn>
{
    public void Configure(EntityTypeBuilder<DeliveryReceivingReturn> entity)
    {
        entity.ToTable("DeliveryReceivingReturns", "Fulfillment");
        entity.HasKey(x => x.Id);
        entity.Property(x => x.Id).ValueGeneratedNever();
        entity.HasIndex(x => new { x.DeliveryId, x.RequestId }).IsUnique();
        entity.HasIndex(x => x.RequisitionId);
        entity.Property(x => x.QuantityReturned).HasPrecision(18, 4);
        entity.Property(x => x.Reason).HasMaxLength(500);
        entity.Property(x => x.StorageLocationLabel).HasMaxLength(250);
        entity.Property(x => x.WarehouseReturnNumber).HasMaxLength(30);
    }
}
