namespace Notifications.Domain.Enums;

/// <summary>
/// Controls how a notification is surfaced in the client.
/// </summary>
public enum NotificationSeverity
{
    /// <summary>
    /// Actionable notification: toast alert, unread bell badge and feed entry.
    /// </summary>
    Critical = 1,

    /// <summary>
    /// Informational notification: unread bell badge and feed entry only.
    /// </summary>
    Standard = 2,

    /// <summary>
    /// Silent audit entry: stored in the history feed without a toast or badge
    /// pop. Audit entries never contribute to the unread badge count.
    /// </summary>
    Audit = 3
}
