using Fulfillment.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Fulfillment.Infrastructure.Persistence.Configurations;

public sealed class FulfillmentEventConfiguration
    : IEntityTypeConfiguration<FulfillmentEvent>
{
    public void Configure(EntityTypeBuilder<FulfillmentEvent> entity)
    {
        entity.ToTable("FulfillmentEvents", "Fulfillment");

        entity.HasKey(x => x.Id);

        entity.Property(x => x.EventType)
            .HasConversion<string>()
            .HasMaxLength(60)
            .IsRequired();

        entity.Property(x => x.EmployeeId).IsRequired();
        entity.Property(x => x.RequisitionId).IsRequired();
        entity.Property(x => x.ReferenceNumber).HasMaxLength(64);
        entity.Property(x => x.Remarks).HasMaxLength(500);
        entity.Property(x => x.PreviousQuantity).HasColumnType("decimal(18,4)");
        entity.Property(x => x.NewQuantity).HasColumnType("decimal(18,4)");
        entity.Property(x => x.OccurredAtUtc).IsRequired();

        entity.HasIndex(x => new { x.FulfillmentRecordId, x.OccurredAtUtc });
        entity.HasIndex(x => x.RequisitionId);
    }
}
