using Notifications.Application.Contracts;
using Notifications.Application.DTOs;
using Notifications.Domain.Entities;

namespace Notifications.Application.Services;

public sealed class NotificationService(
    INotificationRepository repository,
    INotificationRecipientDirectory recipientDirectory,
    INotificationRealtimePublisher realtimePublisher) : INotificationService
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 50;

    public async Task<NotificationResponse?> CreateAsync(
        NotificationMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var recipientUserId =
            await recipientDirectory.GetActiveUserIdByEmployeeIdAsync(
                message.RecipientEmployeeId, cancellationToken);

        if (recipientUserId is null)
            return null;

        // The business key identifies the event. Appending the user id keeps
        // one event addressable for several recipients without colliding.
        var deduplicationKey =
            $"{message.DeduplicationKey}:user:{recipientUserId.Value:N}";

        var existing = await repository.GetByDeduplicationKeyAsync(
            deduplicationKey, cancellationToken);

        if (existing is not null)
            return NotificationResponse.From(existing);

        var notification = new Notification(
            recipientUserId.Value,
            message.RecipientEmployeeId,
            message.DepartmentId,
            message.Type,
            message.Severity,
            message.Title,
            message.Message,
            message.Route,
            deduplicationKey);

        if (!await repository.TryAddAsync(notification, cancellationToken))
        {
            // A concurrent request inserted the same business event first.
            var concurrent = await repository.GetByDeduplicationKeyAsync(
                deduplicationKey, cancellationToken);

            if (concurrent is not null)
                return NotificationResponse.From(concurrent);

            return null;
        }

        // Persistence happened first. Real-time delivery is best effort: an
        // offline or disconnected client still loads the row from REST later.
        try
        {
            await realtimePublisher.PublishAsync(notification, cancellationToken);
        }
        catch
        {
            // Transport failures must never fail the business operation or
            // undo the persisted notification.
        }

        return NotificationResponse.From(notification);
    }

    public async Task<NotificationPageResponse> GetHistoryAsync(
        Guid recipientUserId,
        int page,
        int pageSize,
        bool unreadOnly,
        CancellationToken cancellationToken = default)
    {
        EnsureRecipient(recipientUserId);

        var normalizedPage = page < 1 ? 1 : page;
        var normalizedPageSize = pageSize < 1
            ? DefaultPageSize
            : Math.Min(pageSize, MaxPageSize);

        var (items, totalCount) = await repository.GetPageAsync(
            recipientUserId,
            normalizedPage,
            normalizedPageSize,
            unreadOnly,
            cancellationToken);

        var unreadCount = await repository.CountUnreadBadgeAsync(
            recipientUserId, cancellationToken);

        return new NotificationPageResponse
        {
            Items = items.Select(NotificationResponse.From).ToArray(),
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            TotalCount = totalCount,
            UnreadCount = unreadCount
        };
    }

    public Task<int> GetUnreadCountAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken = default)
    {
        EnsureRecipient(recipientUserId);

        return repository.CountUnreadBadgeAsync(
            recipientUserId, cancellationToken);
    }

    public async Task<bool> MarkAsReadAsync(
        Guid notificationId,
        Guid recipientUserId,
        CancellationToken cancellationToken = default)
    {
        if (notificationId == Guid.Empty)
            return false;

        EnsureRecipient(recipientUserId);

        var notification = await repository.GetByIdAsync(
            notificationId, cancellationToken);

        // Notifications belonging to another user are reported as not found so
        // the endpoint never confirms their existence.
        if (notification is null ||
            notification.RecipientUserId != recipientUserId)
        {
            return false;
        }

        if (notification.IsRead)
            return true;

        notification.MarkAsRead();
        await SaveReadStateAsync(recipientUserId, cancellationToken);
        return true;
    }

    public async Task<int> MarkAllAsReadAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken = default)
    {
        EnsureRecipient(recipientUserId);

        var unread = await repository.GetUnreadAsync(
            recipientUserId, cancellationToken);

        var updated = 0;

        foreach (var notification in unread)
        {
            if (notification.IsRead)
                continue;

            notification.MarkAsRead();
            updated++;
        }

        if (updated > 0)
            await SaveReadStateAsync(recipientUserId, cancellationToken);

        return updated;
    }

    public async Task<int> MarkAsReadByRouteAsync(
        Guid recipientUserId,
        string route,
        CancellationToken cancellationToken = default)
    {
        EnsureRecipient(recipientUserId);

        if (string.IsNullOrWhiteSpace(route))
            return 0;

        var normalizedRoute = route.Trim();

        if (!normalizedRoute.StartsWith('/') ||
            normalizedRoute.StartsWith("//", StringComparison.Ordinal))
        {
            return 0;
        }

        var matches = await repository.GetUnreadByRouteAsync(
            recipientUserId, normalizedRoute, cancellationToken);

        var updated = 0;

        foreach (var notification in matches)
        {
            if (notification.IsRead)
                continue;

            notification.MarkAsRead();
            updated++;
        }

        if (updated > 0)
            await SaveReadStateAsync(recipientUserId, cancellationToken);

        return updated;
    }

    private async Task SaveReadStateAsync(
        Guid recipientUserId, CancellationToken cancellationToken)
    {
        await repository.SaveChangesAsync(cancellationToken);

        try
        {
            await realtimePublisher.PublishReadStateChangedAsync(
                recipientUserId, cancellationToken);
        }
        catch
        {
            // The read state is already saved and can be recovered over REST.
        }
    }

    private static void EnsureRecipient(Guid recipientUserId)
    {
        if (recipientUserId == Guid.Empty)
            throw new ArgumentException(
                "Recipient user ID is required.", nameof(recipientUserId));
    }
}
