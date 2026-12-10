using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Planning.Domain.Entities;

namespace Planning.Infrastructure.Persistence.Configurations;

public sealed class PpmpItemConfiguration
    : IEntityTypeConfiguration<PpmpItem>
{
    public void Configure(EntityTypeBuilder<PpmpItem> builder)
    {
        builder.ToTable(
            "PpmpItems",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_PpmpItems_PlannedQuantity",
                    "[PlannedQuantity] > 0");

                table.HasCheckConstraint(
                    "CK_PpmpItems_EstimatedUnitCost",
                    "[EstimatedUnitCost] >= 0");

                table.HasCheckConstraint(
                    "CK_PpmpItems_ApprovedQuantity",
                    "[ApprovedQuantity] IS NULL OR [ApprovedQuantity] > 0");
            });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.PpmpId)
            .IsRequired();

        builder.Property(x => x.InventoryItemId)
            .IsRequired();

        builder.Property(x => x.PlannedQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.EstimatedUnitCost)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.EstimatedTotalCost)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.ApprovedQuantity)
            .HasPrecision(18, 4);

        builder.Property(x => x.ApprovedUnitCost)
            .HasPrecision(18, 4);

        builder.Property(x => x.ApprovedTotalCost)
            .HasPrecision(18, 4);

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.Property(x => x.UpdatedAtUtc)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.PpmpId, x.InventoryItemId })
            .IsUnique();

        builder.HasIndex(x => x.InventoryItemId);
    }
}
