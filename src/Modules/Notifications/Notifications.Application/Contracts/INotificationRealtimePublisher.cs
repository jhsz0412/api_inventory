using Notifications.Domain.Entities;

namespace Notifications.Application.Contracts;

/// <summary>
/// Best-effort real-time transport. It is called only after the notification
/// row has been saved, so a transport failure never loses the notification.
/// </summary>
public interface INotificationRealtimePublisher
{
    Task PublishAsync(
        Notification notification,
        CancellationToken cancellationToken = default);

    Task PublishReadStateChangedAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken = default);
}
