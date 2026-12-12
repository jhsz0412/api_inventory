using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Requisitions.Domain.Entities;

namespace Requisitions.Infrastructure.Persistence.Configurations;

public sealed class RequisitionIssuanceReturnItemConfiguration
    : IEntityTypeConfiguration<RequisitionIssuanceReturnItem>
{
    public void Configure(EntityTypeBuilder<RequisitionIssuanceReturnItem> builder)
    {
        builder.ToTable(
            "RequisitionIssuanceReturnItems",
            table => table.HasCheckConstraint(
                "CK_RequisitionIssuanceReturnItems_QuantityReturned",
                "[QuantityReturned] > 0"));

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ReturnDocumentId)
            .IsRequired();

        builder.Property(x => x.IssuanceItemId)
            .IsRequired();

        builder.Property(x => x.StorageLocationId)
            .IsRequired();

        builder.Property(x => x.QuantityReturned)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.HasIndex(
            x => new { x.ReturnDocumentId, x.IssuanceItemId })
            .IsUnique();

        // The relationship to the return document is configured on
        // RequisitionIssuanceReturnConfiguration so EF does not create a
        // second shadow foreign key.

        builder.HasOne<RequisitionIssuanceItem>()
            .WithMany()
            .HasForeignKey(x => x.IssuanceItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
