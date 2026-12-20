using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Notifications.Application.Contracts;
using Notifications.Domain.Entities;
using Notifications.Domain.Enums;

namespace Notifications.Infrastructure.Persistence.Repositories;

public sealed class NotificationRepository(NotificationsDbContext context)
    : INotificationRepository
{
    private const int RetentionBatchSize = 500;

    public Task<Notification?> GetByIdAsync(
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        return context.Notifications
            .FirstOrDefaultAsync(
                notification => notification.Id == notificationId,
                cancellationToken);
    }

    public Task<Notification?> GetByDeduplicationKeyAsync(
        string deduplicationKey,
        CancellationToken cancellationToken = default)
    {
        return context.Notifications
            .AsNoTracking()
            .FirstOrDefaultAsync(
                notification =>
                    notification.DeduplicationKey == deduplicationKey,
                cancellationToken);
    }

    public async Task<bool> TryAddAsync(
        Notification notification,
        CancellationToken cancellationToken = default)
    {
        context.Notifications.Add(notification);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception)
            when (IsUniqueConstraintViolation(exception))
        {
            // Another request inserted the same deduplication key between the
            // lookup and the insert. Detach the loser so it cannot be saved on
            // a later SaveChanges call.
            context.Entry(notification).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<(IReadOnlyCollection<Notification> Items, int TotalCount)>
        GetPageAsync(
            Guid recipientUserId,
            int page,
            int pageSize,
            bool unreadOnly,
            CancellationToken cancellationToken = default)
    {
        var query = context.Notifications
            .AsNoTracking()
            .Where(notification =>
                notification.RecipientUserId == recipientUserId);

        if (unreadOnly)
            query = query.Where(notification => !notification.IsRead);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderByDescending(notification => notification.CreatedAtUtc)
            .ThenByDescending(notification => notification.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public Task<int> CountUnreadBadgeAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken = default)
    {
        return context.Notifications
            .CountAsync(
                notification =>
                    notification.RecipientUserId == recipientUserId &&
                    !notification.IsRead &&
                    notification.Severity != NotificationSeverity.Audit,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<Notification>> GetUnreadByRouteAsync(
        Guid recipientUserId,
        string route,
        CancellationToken cancellationToken = default)
    {
        return await context.Notifications
            .Where(notification =>
                notification.RecipientUserId == recipientUserId &&
                !notification.IsRead &&
                notification.Route == route)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<Notification>> GetUnreadAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken = default)
    {
        return await context.Notifications
            .Where(notification =>
                notification.RecipientUserId == recipientUserId &&
                !notification.IsRead)
            .ToListAsync(cancellationToken);
    }

    public Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        return context.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> DeleteReadOlderThanAsync(
        DateTime cutoffUtc,
        CancellationToken cancellationToken = default)
    {
        var removed = 0;

        // Delete in batches so a large cleanup does not lock the table or
        // materialize an unbounded result set.
        while (true)
        {
            var batch = await context.Notifications
                .Where(notification =>
                    notification.IsRead &&
                    notification.ReadAtUtc != null &&
                    notification.ReadAtUtc < cutoffUtc)
                .OrderBy(notification => notification.ReadAtUtc)
                .Take(RetentionBatchSize)
                .ToListAsync(cancellationToken);

            if (batch.Count == 0)
                break;

            context.Notifications.RemoveRange(batch);
            await context.SaveChangesAsync(cancellationToken);
            removed += batch.Count;

            if (batch.Count < RetentionBatchSize)
                break;
        }

        return removed;
    }

    private static bool IsUniqueConstraintViolation(
        DbUpdateException exception)
    {
        return exception.InnerException is SqlException sqlException &&
            sqlException.Number is 2601 or 2627;
    }
}
