using Approvals.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Approvals.Infrastructure.Persistence.Configurations;

public sealed class PpmpApprovalConfiguration
    : IEntityTypeConfiguration<PpmpApproval>
{
    public void Configure(EntityTypeBuilder<PpmpApproval> builder)
    {
        builder.ToTable("PpmpApprovals");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.PpmpId).IsRequired();
        builder.Property(x => x.DepartmentId).IsRequired();
        builder.Property(x => x.IsCompleted).IsRequired();
        builder.Property(x => x.IsRejected).IsRequired();
        builder.Property(x => x.IsCancelled).IsRequired();
        builder.Property(x => x.StartedAtUtc).IsRequired();

        // A PPMP has at most one *open* approval process. Closed processes are
        // kept as history, and a PPMP that was returned for revision and
        // resubmitted starts a new snapshot. The filtered unique index makes
        // this safe even when two submissions race each other.
        builder.HasIndex(x => x.PpmpId)
            .IsUnique()
            .HasFilter(
                "[IsCompleted] = 0 AND [IsRejected] = 0 AND [IsCancelled] = 0")
            .HasDatabaseName("IX_PpmpApprovals_PpmpId_Open");

        builder.HasMany(x => x.Steps)
            .WithOne()
            .HasForeignKey(x => x.PpmpApprovalId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Steps)
            .HasField("_steps")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
