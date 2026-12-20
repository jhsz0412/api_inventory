using Notifications.Domain.Entities;
using Notifications.Domain.Enums;

namespace Notifications.Application.DTOs;

/// <summary>
/// Client-facing notification. Recipient identifiers are deliberately not
/// exposed: the API already scopes every query to the authenticated user.
/// </summary>
public sealed class NotificationResponse
{
    public Guid Id { get; init; }

    public string Type { get; init; } = string.Empty;

    public string Severity { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string Message { get; init; } = string.Empty;

    public string? Route { get; init; }

    public bool IsRead { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime? ReadAtUtc { get; init; }

    public static NotificationResponse From(Notification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);

        return new NotificationResponse
        {
            Id = notification.Id,
            Type = notification.Type.ToString(),
            Severity = notification.Severity.ToString(),
            Title = notification.Title,
            Message = notification.Message,
            Route = notification.Route,
            IsRead = notification.IsRead,
            CreatedAtUtc = notification.CreatedAtUtc,
            ReadAtUtc = notification.ReadAtUtc
        };
    }
}

public sealed class NotificationPageResponse
{
    public IReadOnlyCollection<NotificationResponse> Items { get; init; } = [];

    public int Page { get; init; }

    public int PageSize { get; init; }

    public int TotalCount { get; init; }

    /// <summary>
    /// Unread badge count for the same recipient. Audit entries are excluded.
    /// </summary>
    public int UnreadCount { get; init; }
}

public sealed class NotificationUnreadCountResponse
{
    public int Count { get; init; }
}

public sealed class NotificationMarkAllReadResponse
{
    public int UpdatedCount { get; init; }
}

public sealed class MarkNotificationsReadByRouteRequest
{
    public string Route { get; init; } = string.Empty;
}
