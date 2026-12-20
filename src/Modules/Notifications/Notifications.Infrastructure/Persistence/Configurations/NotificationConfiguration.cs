using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Notifications.Domain.Entities;

namespace Notifications.Infrastructure.Persistence.Configurations;

public sealed class NotificationConfiguration
    : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notifications");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.RecipientUserId).IsRequired();
        builder.Property(x => x.RecipientEmployeeId).IsRequired();
        builder.Property(x => x.DepartmentId);

        builder.Property(x => x.Type)
            .HasConversion<string>()
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(x => x.Severity)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.Title)
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.Message)
            .HasMaxLength(1000)
            .IsRequired();

        builder.Property(x => x.Route)
            .HasMaxLength(500);

        builder.Property(x => x.DeduplicationKey)
            .HasMaxLength(250)
            .IsRequired();

        builder.Property(x => x.IsRead).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.ReadAtUtc);

        builder.Ignore(x => x.CountsTowardUnreadBadge);

        // Idempotency: a retried business action can never create a second
        // notification for the same recipient and event.
        builder.HasIndex(x => x.DeduplicationKey)
            .IsUnique()
            .HasDatabaseName("IX_Notifications_DeduplicationKey");

        // Personal feed and unread badge queries are always scoped to one user.
        builder.HasIndex(x => new
            {
                x.RecipientUserId,
                x.IsRead,
                x.CreatedAtUtc
            })
            .HasDatabaseName("IX_Notifications_Recipient_Unread");

        builder.HasIndex(x => new
            {
                x.RecipientUserId,
                x.CreatedAtUtc
            })
            .HasDatabaseName("IX_Notifications_Recipient_CreatedAt");

        // Auto-dismiss lookup when a user opens a linked resource route.
        builder.HasIndex(x => new
            {
                x.RecipientUserId,
                x.Route
            })
            .HasDatabaseName("IX_Notifications_Recipient_Route");

        // Retention cleanup: read notifications older than the configured
        // retention window.
        builder.HasIndex(x => new
            {
                x.IsRead,
                x.ReadAtUtc
            })
            .HasDatabaseName("IX_Notifications_Retention");
    }
}
