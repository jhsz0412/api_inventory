using Fulfillment.Application.Contracts;
using Notifications.Application.Contracts;
using Notifications.Application.DTOs;
using Notifications.Domain.Enums;
using Requisitions.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Translates fulfillment lifecycle events into targeted in-app notifications.
///
/// Recipients are always explicit employees: the requisition creator, the
/// requisition recipient, or the active employees of the designated processing
/// department who may accept and read fulfillment work. Nothing is ever sent to
/// an entire department, and the person who performed the action is skipped.
/// </summary>
public sealed class FulfillmentNotificationDispatcher(
    INotificationService notificationService,
    NotificationRecipientDirectory? recipientDirectory = null,
    ILogger<FulfillmentNotificationDispatcher>? logger = null,
    IRequisitionFulfillmentNotificationSink? requisitionNotificationSink = null)
    : IFulfillmentNotificationSink
{
    public Task NotifyAsync(
        FulfillmentNotification notification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        return notification.Kind switch
        {
            FulfillmentNotificationKind.PreparationStarted =>
                NotifyPreparationStartedAsync(notification, cancellationToken),
            FulfillmentNotificationKind.StockShortage =>
                NotifyStockShortageAsync(notification, cancellationToken),
            FulfillmentNotificationKind.Cancelled =>
                NotifyCancelledAsync(notification, cancellationToken),
            FulfillmentNotificationKind.IssuancePosted =>
                NotifyIssuancePostedAsync(notification, cancellationToken),
            _ => Task.CompletedTask
        };
    }

    /// <summary>
    /// A posted issuance document changes stock for the requester and the
    /// recipient. The Requisitions dispatcher owns the wording and reads the
    /// committed requisition to decide whether it was partial or final.
    /// </summary>
    private Task NotifyIssuancePostedAsync(
        FulfillmentNotification notification,
        CancellationToken cancellationToken)
    {
        if (requisitionNotificationSink is null ||
            notification.IssuanceId is not Guid issuanceId ||
            string.IsNullOrWhiteSpace(notification.IssuanceNumber))
        {
            return Task.CompletedTask;
        }

        return requisitionNotificationSink.NotifyAsync(
            new RequisitionFulfillmentNotification(
                RequisitionFulfillmentNotificationKind.IssuancePosted,
                notification.RequisitionId,
                issuanceId,
                notification.IssuanceNumber,
                notification.ActorEmployeeId,
                IssuedByEmployeeId: notification.ActorEmployeeId),
            cancellationToken);
    }

    /// <summary>
    /// The requester learns that processing has begun. This is the only
    /// preparation notification; allocation and packing updates stay silent.
    /// </summary>
    private Task NotifyPreparationStartedAsync(
        FulfillmentNotification notification,
        CancellationToken cancellationToken)
    {
        return NotifyAsync(
            notification.RequestingDepartmentId,
            notification.RequestedByEmployeeId,
            notification.ActorEmployeeId,
            NotificationType.FulfillmentPreparationStarted,
            NotificationSeverity.Standard,
            "Fulfillment preparation started",
            $"Preparation has started for requisition {notification.RequisitionNumber}.",
            RequisitionRoute(notification),
            $"fulfillment:{notification.FulfillmentId:N}:preparation-started",
            cancellationToken);
    }

    /// <summary>
    /// A shortage is actionable for the processing department and relevant for
    /// the requester, whose request cannot be filled in full.
    /// </summary>
    private async Task NotifyStockShortageAsync(
        FulfillmentNotification notification,
        CancellationToken cancellationToken)
    {
        var deduplicationKey = notification.RequisitionItemId is Guid requisitionItemId
            ? $"fulfillment:{notification.FulfillmentId:N}:stock-shortage:item:{requisitionItemId:N}"
            : $"fulfillment:{notification.FulfillmentId:N}:stock-shortage";

        var detail = string.IsNullOrWhiteSpace(notification.Detail)
            ? $"Stock is insufficient to complete requisition {notification.RequisitionNumber}."
            : notification.Detail.Trim();

        foreach (var employeeId in await GetProcessingEmployeesAsync(
                     notification.ProcessingDepartmentId,
                     cancellationToken))
        {
            await NotifyAsync(
                notification.ProcessingDepartmentId,
                employeeId,
                notification.ActorEmployeeId,
                NotificationType.FulfillmentStockShortage,
                NotificationSeverity.Critical,
                "Insufficient stock for fulfillment",
                detail,
                FulfillmentRoute(notification),
                deduplicationKey,
                cancellationToken);
        }

        await NotifyAsync(
            notification.RequestingDepartmentId,
            notification.RequestedByEmployeeId,
            notification.ActorEmployeeId,
            NotificationType.FulfillmentStockShortage,
            NotificationSeverity.Standard,
            "Insufficient stock for your requisition",
            detail,
            RequisitionRoute(notification),
            deduplicationKey,
            cancellationToken);
    }

    /// <summary>
    /// A cancellation concerns the requester and the processing department
    /// that was working on it.
    /// </summary>
    private async Task NotifyCancelledAsync(
        FulfillmentNotification notification,
        CancellationToken cancellationToken)
    {
        var detail = string.IsNullOrWhiteSpace(notification.Detail)
            ? $"Fulfillment for requisition {notification.RequisitionNumber} was cancelled."
            : $"Fulfillment for requisition {notification.RequisitionNumber} was " +
              $"cancelled: {notification.Detail.Trim()}";

        var deduplicationKey = $"fulfillment:{notification.FulfillmentId:N}:cancelled";

        await NotifyAsync(
            notification.RequestingDepartmentId,
            notification.RequestedByEmployeeId,
            notification.ActorEmployeeId,
            NotificationType.FulfillmentCancelled,
            NotificationSeverity.Standard,
            "Fulfillment cancelled",
            detail,
            RequisitionRoute(notification),
            deduplicationKey,
            cancellationToken);

        foreach (var employeeId in await GetProcessingEmployeesAsync(
                     notification.ProcessingDepartmentId,
                     cancellationToken))
        {
            await NotifyAsync(
                notification.ProcessingDepartmentId,
                employeeId,
                notification.ActorEmployeeId,
                NotificationType.FulfillmentCancelled,
                NotificationSeverity.Standard,
                "Fulfillment cancelled",
                detail,
                FulfillmentRoute(notification),
                deduplicationKey,
                cancellationToken);
        }
    }

    /// <summary>
    /// Processing recipients are the active employees of the designated
    /// processing department who may both read and accept fulfillment work.
    /// </summary>
    private async Task<IReadOnlyList<Guid>> GetProcessingEmployeesAsync(
        Guid departmentId,
        CancellationToken cancellationToken)
    {
        if (recipientDirectory is null || departmentId == Guid.Empty)
            return [];

        return await recipientDirectory.GetFulfillmentAcceptorsAsync(
            departmentId,
            cancellationToken);
    }

    private async Task NotifyAsync(
        Guid departmentId,
        Guid recipientEmployeeId,
        Guid actorEmployeeId,
        NotificationType type,
        NotificationSeverity severity,
        string title,
        string message,
        string route,
        string deduplicationKey,
        CancellationToken cancellationToken)
    {
        // Never notify the person who performed the action.
        if (recipientEmployeeId == Guid.Empty ||
            recipientEmployeeId == actorEmployeeId)
        {
            return;
        }

        try
        {
            await notificationService.CreateAsync(
                new NotificationMessage(
                    recipientEmployeeId,
                    departmentId == Guid.Empty ? null : departmentId,
                    type,
                    severity,
                    title,
                    message,
                    route,
                    deduplicationKey),
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // The fulfillment state is already committed. Notification
            // delivery must never turn a successful operation into an error.
            logger?.LogWarning(
                exception,
                "Failed to create {NotificationType} notification for employee {EmployeeId}.",
                type,
                recipientEmployeeId);
        }
    }

    private static string RequisitionRoute(FulfillmentNotification notification) =>
        $"/requisitions/{notification.RequisitionId}";

    private static string FulfillmentRoute(FulfillmentNotification notification) =>
        $"/requisitions/{notification.RequisitionId}/fulfillment";
}
