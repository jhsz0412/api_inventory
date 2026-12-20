namespace BuildingBlocks.Application.Notifications;

/// <summary>
/// Administrative events that Identity and Organization services already
/// produce. The application modules state what happened; the API host decides
/// which active administrators are authorized to receive it.
/// </summary>
public enum SystemNotificationKind
{
    /// <summary>An active employee account was deactivated.</summary>
    EmployeeDeactivated = 1,

    /// <summary>A role assignment, role permission or permission changed.</summary>
    RolePermissionChanged = 2
}

/// <summary>
/// Immutable facts an administrative notification needs.
/// </summary>
public sealed record SystemNotification(
    SystemNotificationKind Kind,
    Guid EventId,
    string Summary,
    string Route,
    Guid? DepartmentId = null,
    Guid? TargetEmployeeId = null,
    Guid? TargetUserId = null,
    Guid? RoleId = null);

/// <summary>
/// Cross-module port implemented in the API host. Identity and Organization
/// never reference the Notifications module directly, and a notification
/// failure can never fail an administrative change that already committed.
/// </summary>
public interface ISystemNotificationSink
{
    Task NotifyAsync(
        SystemNotification notification,
        CancellationToken cancellationToken = default);
}
