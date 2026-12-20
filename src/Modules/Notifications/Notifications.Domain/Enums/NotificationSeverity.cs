namespace Notifications.Domain.Enums;

/// <summary>
/// Controls how a notification is surfaced in the client.
/// </summary>
public enum NotificationSeverity
{
    /// <summary>
    /// Actionable notification with optional sound.
    /// </summary>
    Critical = 1,

    /// <summary>
    /// Informational notification included in the unread badge.
    /// </summary>
    Standard = 2,

    /// <summary>
    /// Audit entry excluded from the unread badge.
    /// </summary>
    Audit = 3
}
