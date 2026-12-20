using Notifications.Application.DTOs;

namespace Notifications.Application.Contracts;

public interface INotificationService
{
    /// <summary>
    /// Persists a notification for the employee's active user account and then
    /// publishes it in real time. Returns <see langword="null"/> when the
    /// employee has no active user account.
    ///
    /// Creation is idempotent: the same deduplication key returns the existing
    /// notification instead of inserting a duplicate.
    /// </summary>
    Task<NotificationResponse?> CreateAsync(
        NotificationMessage message,
        CancellationToken cancellationToken = default);

    Task<NotificationPageResponse> GetHistoryAsync(
        Guid recipientUserId,
        int page,
        int pageSize,
        bool unreadOnly,
        CancellationToken cancellationToken = default);

    Task<int> GetUnreadCountAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks one notification read. Returns <see langword="false"/> when the
    /// notification does not exist or belongs to another user.
    /// </summary>
    Task<bool> MarkAsReadAsync(
        Guid notificationId,
        Guid recipientUserId,
        CancellationToken cancellationToken = default);

    Task<int> MarkAllAsReadAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Auto-dismiss: marks unread notifications linked to the route the user
    /// just opened. Returns the number of notifications updated.
    /// </summary>
    Task<int> MarkAsReadByRouteAsync(
        Guid recipientUserId,
        string route,
        CancellationToken cancellationToken = default);
}
