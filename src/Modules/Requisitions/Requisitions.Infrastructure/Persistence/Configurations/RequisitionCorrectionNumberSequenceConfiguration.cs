using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Requisitions.Domain.Entities;

namespace Requisitions.Infrastructure.Persistence.Configurations;

public sealed class RequisitionCorrectionNumberSequenceConfiguration
    : IEntityTypeConfiguration<RequisitionCorrectionNumberSequence>
{
    public void Configure(
        EntityTypeBuilder<RequisitionCorrectionNumberSequence> builder)
    {
        builder.ToTable(
            "RequisitionCorrectionNumberSequences",
            table => table.HasCheckConstraint(
                "CK_RequisitionCorrectionNumberSequences_Month",
                "[Month] >= 1 AND [Month] <= 12"));
        builder.HasKey(x => new { x.Year, x.Month });
        builder.Property(x => x.Year)
            .IsRequired();
        builder.Property(x => x.Month)
            .IsRequired();
        builder.Property(x => x.LastNumber)
            .IsRequired();
    }
}
