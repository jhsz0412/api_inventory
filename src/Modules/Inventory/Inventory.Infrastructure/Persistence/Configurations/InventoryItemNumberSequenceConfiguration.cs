using Inventory.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure.Persistence.Configurations;

public sealed class InventoryItemNumberSequenceConfiguration
    : IEntityTypeConfiguration<InventoryItemNumberSequence>
{
    public void Configure(
        EntityTypeBuilder<InventoryItemNumberSequence> builder)
    {
        builder.ToTable(
            "InventoryItemNumberSequences",
            table =>
            {
                table.HasCheckConstraint(
                    "CK_InventoryItemNumberSequences_Singleton",
                    "[Id] = 1");

                table.HasCheckConstraint(
                    "CK_InventoryItemNumberSequences_LastNumber",
                    "[LastNumber] >= 0");
            });

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .ValueGeneratedNever()
            .IsRequired();

        builder.Property(x => x.LastNumber)
            .IsRequired();
    }
}
