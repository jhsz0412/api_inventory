using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Requisitions.Domain.Entities;

namespace Requisitions.Infrastructure.Persistence.Configurations;

public sealed class RequisitionIssuanceCorrectionConfiguration
    : IEntityTypeConfiguration<RequisitionIssuanceCorrection>
{
    public void Configure(EntityTypeBuilder<RequisitionIssuanceCorrection> builder)
    {
        builder.ToTable("RequisitionIssuanceCorrections");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ReferenceNumber)
            .HasMaxLength(30)
            .IsRequired();

        builder.HasIndex(x => x.ReferenceNumber)
            .IsUnique();

        builder.Property(x => x.RequisitionId)
            .IsRequired();

        builder.Property(x => x.IssuanceDocumentId)
            .IsRequired();

        // A request idempotency identifier may only replay the payload it
        // was originally used for, so the same request cannot create a
        // second correction.
        builder.Property(x => x.ClientRequestId)
            .IsRequired();

        builder.HasIndex(
            x => new { x.RequisitionId, x.ClientRequestId })
            .IsUnique();

        builder.Property(x => x.CorrectedByEmployeeId)
            .IsRequired();

        builder.Property(x => x.CorrectedAtUtc)
            .IsRequired();

        builder.Property(x => x.Remarks)
            .HasMaxLength(500);

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.Property(x => x.UpdatedAtUtc)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasMany(x => x.Items)
            .WithOne()
            .HasForeignKey(x => x.CorrectionDocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne<Requisition>()
            .WithMany()
            .HasForeignKey(x => x.RequisitionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
