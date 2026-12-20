using Notifications.Domain.Entities;

namespace Notifications.Application.Contracts;

public interface INotificationRepository
{
    Task<Notification?> GetByIdAsync(
        Guid notificationId,
        CancellationToken cancellationToken = default);

    Task<Notification?> GetByDeduplicationKeyAsync(
        string deduplicationKey,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns <see langword="true"/> when the row was inserted. Returns
    /// <see langword="false"/> when the deduplication key already exists, so a
    /// retry can load the existing row instead of failing.
    /// </summary>
    Task<bool> TryAddAsync(
        Notification notification,
        CancellationToken cancellationToken = default);

    Task<(IReadOnlyCollection<Notification> Items, int TotalCount)>
        GetPageAsync(
            Guid recipientUserId,
            int page,
            int pageSize,
            bool unreadOnly,
            CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts unread notifications that belong to the badge, which excludes
    /// <see cref="Notifications.Domain.Enums.NotificationSeverity.Audit"/>.
    /// </summary>
    Task<int> CountUnreadBadgeAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Notification>> GetUnreadByRouteAsync(
        Guid recipientUserId,
        string route,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Notification>> GetUnreadAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes read notifications whose read timestamp is older than the
    /// cutoff. Returns the number of removed rows.
    /// </summary>
    Task<int> DeleteReadOlderThanAsync(
        DateTime cutoffUtc,
        CancellationToken cancellationToken = default);
}
