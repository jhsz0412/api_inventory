using Fulfillment.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fulfillment.Infrastructure.Persistence.Configurations;

public sealed class FulfillmentRecordConfiguration
    : IEntityTypeConfiguration<FulfillmentRecord>
{
    public void Configure(EntityTypeBuilder<FulfillmentRecord> entity)
    {
        entity.ToTable("FulfillmentRecords", "Fulfillment");

        entity.HasKey(x => x.Id);

        entity.Property(x => x.RequisitionNumber)
            .HasMaxLength(30)
            .IsRequired();

        entity.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired();

        entity.Property(x => x.ProcessingDepartmentId).IsRequired();
        entity.Property(x => x.RequestingDepartmentId).IsRequired();
        entity.Property(x => x.RequestedByEmployeeId).IsRequired();
        entity.Property(x => x.AcceptedByEmployeeId).IsRequired();
        entity.Property(x => x.AcceptedAtUtc).IsRequired();
        entity.Property(x => x.FinalApprovedAtUtc).IsRequired();
        entity.Property(x => x.HoldReason).HasMaxLength(500);
        entity.Property(x => x.CreatedAtUtc).IsRequired();
        entity.Property(x => x.UpdatedAtUtc).IsRequired();
        entity.Property(x => x.RowVersion).IsRowVersion();

        // One fulfillment record per requisition prevents duplicates and
        // protects concurrent acceptance at the database level.
        entity.HasIndex(x => x.RequisitionId)
            .IsUnique()
            .HasDatabaseName("UX_FulfillmentRecords_RequisitionId");

        entity.HasIndex(x => x.FinalApprovedAtUtc);

        entity.HasMany(x => x.Items)
            .WithOne()
            .HasForeignKey(x => x.FulfillmentRecordId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.Events)
            .WithOne()
            .HasForeignKey(x => x.FulfillmentRecordId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Navigation(x => x.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        entity.Navigation(x => x.Events)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        entity.HasMany(x => x.PickingRecords)
            .WithOne()
            .HasForeignKey(x => x.FulfillmentRecordId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasMany(x => x.Packages)
            .WithOne()
            .HasForeignKey(x => x.FulfillmentRecordId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.Navigation(x => x.PickingRecords)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        entity.Navigation(x => x.Packages)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
