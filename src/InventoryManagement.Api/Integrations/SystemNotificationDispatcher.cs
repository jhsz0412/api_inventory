using BuildingBlocks.Application.Notifications;
using BuildingBlocks.Application.Security;
using Notifications.Application.Contracts;
using Notifications.Application.DTOs;
using Notifications.Domain.Enums;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Translates committed administrative events from Identity and Organization
/// services into targeted notifications for active System Administrators.
///
/// Recipient resolution goes through the role directory, which excludes
/// inactive users and inactive employees. The acting administrator and the
/// deactivated employee are never notified, and each business event uses a
/// stable deduplication key so retries cannot create duplicates.
/// </summary>
public sealed class SystemNotificationDispatcher(
    INotificationService notificationService,
    INotificationRoleRecipientDirectory roleRecipientDirectory,
    IAccessContextProvider accessContextProvider,
    ILogger<SystemNotificationDispatcher>? logger = null)
    : ISystemNotificationSink
{
    public async Task NotifyAsync(
        SystemNotification notification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var recipientEmployeeIds = await roleRecipientDirectory
            .GetActiveEmployeeIdsByRoleNameAsync(
                ApprovalNotificationDispatcher.SystemAdministratorRoleName,
                cancellationToken);

        if (recipientEmployeeIds.Count == 0)
            return;

        var actorEmployeeId = await GetActorEmployeeIdAsync(cancellationToken);
        var copy = GetCopy(notification);

        foreach (var recipientEmployeeId in recipientEmployeeIds.Distinct())
        {
            // The acting administrator and a deactivated employee are never
            // notified about the administrative change.
            if (recipientEmployeeId == Guid.Empty ||
                recipientEmployeeId == actorEmployeeId ||
                recipientEmployeeId == notification.TargetEmployeeId)
            {
                continue;
            }

            try
            {
                await notificationService.CreateAsync(
                    new NotificationMessage(
                        recipientEmployeeId,
                        notification.DepartmentId,
                        copy.Type,
                        NotificationSeverity.Standard,
                        copy.Title,
                        notification.Summary,
                        notification.Route,
                        $"system:{copy.Key}:{notification.EventId:N}"),
                    cancellationToken);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                // The administrative change is already committed.
                logger?.LogWarning(
                    exception,
                    "Failed to create {NotificationType} notification for employee {EmployeeId}.",
                    copy.Type,
                    recipientEmployeeId);
            }
        }
    }

    private async Task<Guid> GetActorEmployeeIdAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            var access = await accessContextProvider.GetAsync(cancellationToken);
            return access?.EmployeeId ?? Guid.Empty;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return Guid.Empty;
        }
    }

    private static NotificationCopy GetCopy(SystemNotification notification)
    {
        return notification.Kind switch
        {
            SystemNotificationKind.EmployeeDeactivated => new NotificationCopy(
                NotificationType.EmployeeDeactivated,
                "employee-deactivated",
                "Employee deactivated"),
            SystemNotificationKind.RolePermissionChanged => new NotificationCopy(
                NotificationType.RolePermissionChanged,
                "role-permission-changed",
                "Role or permission changed"),
            _ => throw new ArgumentOutOfRangeException(
                nameof(notification),
                notification.Kind,
                "Unsupported system notification kind.")
        };
    }

    private sealed record NotificationCopy(
        NotificationType Type,
        string Key,
        string Title);
}
