using Approvals.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Approvals.Infrastructure.Persistence.Configurations;

public sealed class DepartmentApprovalWorkflowConfiguration
    : IEntityTypeConfiguration<DepartmentApprovalWorkflow>
{
    public void Configure(EntityTypeBuilder<DepartmentApprovalWorkflow> builder)
    {
        builder.ToTable("DepartmentApprovalWorkflows");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.ApprovalType)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.Name)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.IsActive).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();

        // Workflow names must be unique inside a department for a given
        // approval type. The same name may exist once for requisitions and once
        // for PPMPs in the same department.
        builder.HasIndex(x => new
        {
            x.DepartmentId,
            x.ApprovalType,
            x.Name
        }).IsUnique();

        // A department can have at most one active workflow per approval type.
        // The filtered unique index makes this safe even when two requests
        // activate different workflows of the same type at the same time. A
        // requisition workflow and a PPMP workflow may both be active.
        builder.HasIndex(x => new
        {
            x.DepartmentId,
            x.ApprovalType
        })
            .IsUnique()
            .HasFilter("[IsActive] = 1")
            .HasDatabaseName(
                "IX_DepartmentApprovalWorkflows_DepartmentId_Type_Active");

        builder.HasMany(x => x.Steps)
            .WithOne()
            .HasForeignKey(x => x.DepartmentApprovalWorkflowId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(x => x.Steps)
            .HasField("_steps")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
