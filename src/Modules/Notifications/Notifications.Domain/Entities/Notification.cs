using Notifications.Domain.Enums;

namespace Notifications.Domain.Entities;

/// <summary>
/// A persisted in-app notification owned by exactly one user.
///
/// The database row is the source of truth. The real-time SignalR push is only
/// a transport that follows a successful save, so a user who is offline still
/// receives the notification when the feed is loaded from REST.
/// </summary>
public sealed class Notification
{
    private const int MaxTitleLength = 200;
    private const int MaxMessageLength = 1000;
    private const int MaxRouteLength = 500;
    private const int MaxDeduplicationKeyLength = 250;

    public Guid Id { get; private set; }

    /// <summary>
    /// Identity user that owns the notification. SignalR targets this user id.
    /// </summary>
    public Guid RecipientUserId { get; private set; }

    /// <summary>
    /// Employee the notification was selected for. Kept for audit and
    /// troubleshooting; it is not used for authorization.
    /// </summary>
    public Guid RecipientEmployeeId { get; private set; }

    /// <summary>
    /// Department the related business record belongs to. Notifications are
    /// always delivered to explicit recipients, never to a department broadcast.
    /// </summary>
    public Guid? DepartmentId { get; private set; }

    public NotificationType Type { get; private set; }

    public NotificationSeverity Severity { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string Message { get; private set; } = string.Empty;

    /// <summary>
    /// Internal application route opened when the user selects the
    /// notification. External URLs are rejected.
    /// </summary>
    public string? Route { get; private set; }

    /// <summary>
    /// Stable key that makes notification creation idempotent across retries.
    /// The recipient user id is appended by the application service so the
    /// same business event can still notify several distinct recipients.
    /// </summary>
    public string DeduplicationKey { get; private set; } = string.Empty;

    public bool IsRead { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime? ReadAtUtc { get; private set; }

    /// <summary>
    /// Audit entries are persisted in the feed but never increase the unread
    /// badge or trigger a toast.
    /// </summary>
    public bool CountsTowardUnreadBadge =>
        Severity != NotificationSeverity.Audit;

    private Notification()
    {
    }

    public Notification(
        Guid recipientUserId,
        Guid recipientEmployeeId,
        Guid? departmentId,
        NotificationType type,
        NotificationSeverity severity,
        string title,
        string message,
        string? route,
        string deduplicationKey,
        DateTime? createdAtUtc = null)
    {
        if (recipientUserId == Guid.Empty)
            throw new ArgumentException(
                "Recipient user ID is required.", nameof(recipientUserId));

        if (recipientEmployeeId == Guid.Empty)
            throw new ArgumentException(
                "Recipient employee ID is required.",
                nameof(recipientEmployeeId));

        if (!Enum.IsDefined(type))
            throw new ArgumentException(
                "A valid notification type is required.", nameof(type));

        if (!Enum.IsDefined(severity))
            throw new ArgumentException(
                "A valid notification severity is required.",
                nameof(severity));

        Title = NormalizeRequired(title, MaxTitleLength, nameof(title));
        Message = NormalizeRequired(
            message, MaxMessageLength, nameof(message));
        Route = NormalizeRoute(route);
        DeduplicationKey = NormalizeRequired(
            deduplicationKey,
            MaxDeduplicationKeyLength,
            nameof(deduplicationKey));

        Id = Guid.NewGuid();
        RecipientUserId = recipientUserId;
        RecipientEmployeeId = recipientEmployeeId;
        DepartmentId = departmentId == Guid.Empty ? null : departmentId;
        Type = type;
        Severity = severity;
        IsRead = false;
        CreatedAtUtc = createdAtUtc ?? DateTime.UtcNow;
    }

    /// <summary>
    /// Marks the notification as read. Repeated calls keep the first read
    /// timestamp so a retry cannot rewrite history.
    /// </summary>
    public void MarkAsRead(DateTime? readAtUtc = null)
    {
        if (IsRead)
            return;

        IsRead = true;
        ReadAtUtc = readAtUtc ?? DateTime.UtcNow;
    }

    private static string NormalizeRequired(
        string value,
        int maxLength,
        string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException(
                "Value is required.", parameterName);

        var normalized = value.Trim();

        if (normalized.Length > maxLength)
            throw new ArgumentException(
                $"Value cannot exceed {maxLength} characters.",
                parameterName);

        return normalized;
    }

    private static string? NormalizeRoute(string? route)
    {
        if (string.IsNullOrWhiteSpace(route))
            return null;

        var normalized = route.Trim();

        // Only internal application routes are allowed. A notification must
        // never be able to redirect the client to an external site.
        if (!normalized.StartsWith('/') ||
            normalized.StartsWith("//", StringComparison.Ordinal) ||
            normalized.Contains("://", StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "Notification routes must be internal application paths.",
                nameof(route));
        }

        if (normalized.Length > MaxRouteLength)
            throw new ArgumentException(
                $"Notification routes cannot exceed {MaxRouteLength} characters.",
                nameof(route));

        return normalized;
    }
}
