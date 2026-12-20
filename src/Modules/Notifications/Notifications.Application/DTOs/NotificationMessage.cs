using Notifications.Domain.Enums;

namespace Notifications.Application.DTOs;

/// <summary>
/// A notification the application wants to create for one employee. The
/// recipient user id is resolved from Identity data by the notification
/// service, so business modules never need to know user accounts.
/// </summary>
public sealed record NotificationMessage(
    Guid RecipientEmployeeId,
    Guid? DepartmentId,
    NotificationType Type,
    NotificationSeverity Severity,
    string Title,
    string Message,
    string? Route,
    string DeduplicationKey);
