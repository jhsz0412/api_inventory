using Approvals.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Approvals.Infrastructure.Persistence.Configurations;

public sealed class PpmpApprovalStepConfiguration
    : IEntityTypeConfiguration<PpmpApprovalStep>
{
    public void Configure(EntityTypeBuilder<PpmpApprovalStep> builder)
    {
        builder.ToTable("PpmpApprovalSteps");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ApproverEmployeeId).IsRequired();
        builder.Property(x => x.SequenceOrder).IsRequired();
        builder.Property(x => x.Status).IsRequired();
        builder.Property(x => x.ActedAtUtc);
        builder.Property(x => x.Comments).HasMaxLength(2000);

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new
        {
            x.PpmpApprovalId,
            x.SequenceOrder
        }).IsUnique();
    }
}
