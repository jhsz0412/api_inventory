using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Requisitions.Domain.Entities;

namespace Requisitions.Infrastructure.Persistence.Configurations;

public sealed class RequisitionIssuanceItemConfiguration
    : IEntityTypeConfiguration<RequisitionIssuanceItem>
{
    public void Configure(EntityTypeBuilder<RequisitionIssuanceItem> builder)
    {
        builder.ToTable(
            "RequisitionIssuanceItems",
            table => table.HasCheckConstraint(
                "CK_RequisitionIssuanceItems_QuantityIssued",
                "[QuantityIssued] > 0"));

        builder.HasKey(x => x.Id);

        builder.Property(x => x.IssuanceDocumentId)
            .IsRequired();

        builder.Property(x => x.RequisitionItemId)
            .IsRequired();

        builder.Property(x => x.InventoryItemId)
            .IsRequired();

        builder.Property(x => x.StorageLocationId)
            .IsRequired();

        builder.Property(x => x.QuantityIssued)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.HasIndex(x => new
        {
            x.IssuanceDocumentId,
            x.RequisitionItemId
        }).IsUnique();

        builder.HasIndex(x => new
        {
            x.IssuanceDocumentId,
            x.InventoryItemId,
            x.StorageLocationId
        }).IsUnique();

        builder.HasIndex(x => x.InventoryItemId);

        builder.HasIndex(x => x.StorageLocationId);

        builder.HasOne<RequisitionItem>()
            .WithMany()
            .HasForeignKey(x => x.RequisitionItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
