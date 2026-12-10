using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Planning.Domain.Entities;

namespace Planning.Infrastructure.Persistence.Configurations;

public sealed class PpmpApprovalHistoryConfiguration
    : IEntityTypeConfiguration<PpmpApprovalHistory>
{
    public void Configure(EntityTypeBuilder<PpmpApprovalHistory> builder)
    {
        builder.ToTable("PpmpApprovalHistories");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.PpmpId)
            .IsRequired();

        builder.Property(x => x.Action)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(x => x.PreviousStatus)
            .HasMaxLength(50);

        builder.Property(x => x.NewStatus)
            .HasMaxLength(50);

        builder.Property(x => x.Comments)
            .HasMaxLength(2000);

        builder.Property(x => x.OccurredAtUtc)
            .IsRequired();

        builder.HasIndex(x => new { x.PpmpId, x.OccurredAtUtc });
    }
}
