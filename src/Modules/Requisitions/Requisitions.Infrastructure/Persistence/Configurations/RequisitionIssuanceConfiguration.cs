using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Requisitions.Domain.Entities;

namespace Requisitions.Infrastructure.Persistence.Configurations;

public sealed class RequisitionIssuanceConfiguration
    : IEntityTypeConfiguration<RequisitionIssuance>
{
    public void Configure(EntityTypeBuilder<RequisitionIssuance> builder)
    {
        builder.ToTable("RequisitionIssuances");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.IssuanceNumber)
            .HasMaxLength(30)
            .IsRequired();

        builder.HasIndex(x => x.IssuanceNumber)
            .IsUnique();

        builder.Property(x => x.RequisitionId)
            .IsRequired();

        builder.HasIndex(x => x.RequisitionId)
            .HasDatabaseName("IX_RequisitionIssuances_RequisitionId");

        // Phase 4 allows one issued document per RIS. The filter keeps the
        // index from blocking future draft or cancelled documents.
        builder.HasIndex(
                x => x.RequisitionId,
                "UX_RequisitionIssuances_RequisitionId_Issued")
            .IsUnique()
            .HasFilter("[Status] = 'Issued'");

        builder.Property(x => x.IssuedByEmployeeId)
            .IsRequired();

        builder.HasIndex(x => x.IssuedByEmployeeId);

        builder.Property(x => x.IssuedAtUtc)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(30)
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
            .HasForeignKey(x => x.IssuanceDocumentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne<Requisition>()
            .WithMany()
            .HasForeignKey(x => x.RequisitionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
