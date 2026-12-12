using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Requisitions.Domain.Entities;

namespace Requisitions.Infrastructure.Persistence.Configurations;

public sealed class RequisitionIssuanceCorrectionItemConfiguration
    : IEntityTypeConfiguration<RequisitionIssuanceCorrectionItem>
{
    public void Configure(EntityTypeBuilder<RequisitionIssuanceCorrectionItem> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.CorrectionDocumentId)
            .IsRequired();

        builder.Property(x => x.IssuanceItemId)
            .IsRequired();

        builder.Property(x => x.OriginalQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.CorrectedQuantity)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        // Each issuance item can be corrected at most once.
        builder.HasIndex(x => x.IssuanceItemId)
            .IsUnique();

        // The relationship to the correction document is configured on
        // RequisitionIssuanceCorrectionConfiguration so EF does not create
        // a second shadow foreign key.

        builder.HasOne<RequisitionIssuanceItem>()
            .WithMany()
            .HasForeignKey(x => x.IssuanceItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
