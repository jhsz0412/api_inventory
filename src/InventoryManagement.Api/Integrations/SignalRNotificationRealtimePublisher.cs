using Microsoft.AspNetCore.SignalR;
using Notifications.Application.Contracts;
using Notifications.Application.DTOs;
using Notifications.Domain.Entities;
using Notifications.Presentation.Hubs;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Pushes a persisted notification to the owning user's connections only.
/// Never broadcasts to all clients and never sends to a department group.
/// </summary>
public sealed class SignalRNotificationRealtimePublisher(
    IHubContext<NotificationsHub> hubContext,
    ILogger<SignalRNotificationRealtimePublisher> logger)
    : INotificationRealtimePublisher
{
    public const string ReceiveNotificationMethod = "ReceiveNotification";
    public const string NotificationReadStateChangedMethod = "NotificationReadStateChanged";

    public async Task PublishAsync(
        Notification notification,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var payload = NotificationResponse.From(notification);

            await hubContext.Clients
                .User(notification.RecipientUserId.ToString())
                .SendAsync(
                    ReceiveNotificationMethod,
                    payload,
                    cancellationToken);
        }
        catch (Exception exception)
        {
            // The row is already persisted. A transport failure only delays
            // delivery until the client hydrates from REST.
            logger.LogWarning(
                exception,
                "Failed to push notification {NotificationId} to user {UserId}.",
                notification.Id,
                notification.RecipientUserId);
        }
    }

    public async Task PublishReadStateChangedAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await hubContext.Clients
                .User(recipientUserId.ToString())
                .SendAsync(NotificationReadStateChangedMethod, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Failed to push a notification read-state change to user {UserId}.",
                recipientUserId);
        }
    }
}
