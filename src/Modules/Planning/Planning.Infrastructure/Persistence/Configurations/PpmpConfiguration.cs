using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Planning.Domain.Entities;

namespace Planning.Infrastructure.Persistence.Configurations;

public sealed class PpmpConfiguration
    : IEntityTypeConfiguration<Ppmp>
{
    public void Configure(EntityTypeBuilder<Ppmp> builder)
    {
        builder.ToTable(
            "Ppmps",
            table => table.HasCheckConstraint(
                "CK_Ppmps_TotalEstimatedBudget",
                "[TotalEstimatedBudget] >= 0"));

        builder.HasKey(x => x.Id);

        builder.Property(x => x.FiscalYearId)
            .IsRequired();

        builder.Property(x => x.DepartmentId)
            .IsRequired();

        builder.Property(x => x.CreatedByEmployeeId);

        builder.Property(x => x.Code)
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasMaxLength(1000);

        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(x => x.TotalEstimatedBudget)
            .HasPrecision(18, 4)
            .IsRequired();

        builder.Property(x => x.SubmittedAtUtc);

        builder.Property(x => x.ApprovedAtUtc);

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.Property(x => x.UpdatedAtUtc)
            .IsRequired();

        builder.Property(x => x.RowVersion)
            .IsRowVersion();

        builder.HasIndex(x => new { x.FiscalYearId, x.DepartmentId })
            .IsUnique();

        builder.HasIndex(x => new { x.FiscalYearId, x.Code })
            .IsUnique();

        builder.HasOne<FiscalYear>()
            .WithMany()
            .HasForeignKey(x => x.FiscalYearId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Items)
            .WithOne()
            .HasForeignKey(x => x.PpmpId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(x => x.ApprovalHistory)
            .WithOne()
            .HasForeignKey(x => x.PpmpId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.ApprovalHistory)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
