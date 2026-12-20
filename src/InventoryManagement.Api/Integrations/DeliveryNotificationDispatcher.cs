using Delivery.Application.Contracts;
using Notifications.Application.Contracts;
using Notifications.Application.DTOs;
using Notifications.Domain.Enums;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Entities;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Translates delivery lifecycle events into targeted in-app notifications.
///
/// Requisition updates always go to the creator and designated recipient, but
/// only when they can currently view the requisition. Processing-department
/// notices go only to active employees of the designated processing
/// department who may read deliveries; other departments are never included.
/// The employee who performed the action is never notified, and a
/// notification failure never fails the committed delivery operation.
/// </summary>
public sealed class DeliveryNotificationDispatcher(
    INotificationService notificationService,
    IRequisitionRepository requisitionRepository,
    NotificationRecipientDirectory recipientDirectory,
    Delivery.Application.Contracts.IProcessingDepartmentDirectory processingDepartmentDirectory,
    ILogger<DeliveryNotificationDispatcher>? logger = null)
    : IDeliveryNotificationSink
{
    public async Task NotifyAsync(
        DeliveryNotification notification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        // Without the committed requisition there is no creator, recipient or
        // route to notify. The delivery operation itself is already committed.
        var requisition = await requisitionRepository.GetByIdAsync(
            notification.RequisitionId,
            cancellationToken);

        if (requisition is null)
            return;

        switch (notification.Kind)
        {
            case DeliveryNotificationKind.Created:
            case DeliveryNotificationKind.PreparationStarted:
            case DeliveryNotificationKind.ReadyForDispatch:
            case DeliveryNotificationKind.Dispatched:
            case DeliveryNotificationKind.RequisitionFulfilled:
                await NotifyRequisitionPartiesAsync(
                    requisition,
                    notification,
                    cancellationToken);
                break;

            case DeliveryNotificationKind.Cancelled:
                await NotifyCancelledAsync(
                    requisition,
                    notification,
                    cancellationToken);
                break;

            case DeliveryNotificationKind.FulfillmentRecovered:
                await NotifyRecoveredAsync(
                    requisition,
                    notification,
                    cancellationToken);
                break;
        }
    }

    private async Task NotifyRequisitionPartiesAsync(
        Requisition requisition,
        DeliveryNotification notification,
        CancellationToken cancellationToken)
    {
        var copy = GetCopy(requisition, notification);

        foreach (var employeeId in new[]
                 {
                     requisition.RequestedByEmployeeId,
                     requisition.ReceivedByEmployeeId ?? Guid.Empty
                 }.Distinct())
        {
            await NotifyRequisitionViewerAsync(
                requisition,
                employeeId,
                notification.ActorEmployeeId,
                copy,
                cancellationToken);
        }
    }

    /// <summary>
    /// A cancellation concerns the requester, the designated recipient, and
    /// the relevant processing users who can view deliveries.
    /// </summary>
    private async Task NotifyCancelledAsync(
        Requisition requisition,
        DeliveryNotification notification,
        CancellationToken cancellationToken)
    {
        var copy = GetCopy(requisition, notification);

        foreach (var employeeId in new[]
                 {
                     requisition.RequestedByEmployeeId,
                     requisition.ReceivedByEmployeeId ?? Guid.Empty
                 }.Distinct())
        {
            await NotifyRequisitionViewerAsync(
                requisition,
                employeeId,
                notification.ActorEmployeeId,
                copy,
                cancellationToken);
        }

        var processingDepartmentId =
            await processingDepartmentDirectory.GetProcessingDepartmentIdAsync(cancellationToken);

        if (processingDepartmentId is not Guid departmentId || departmentId == Guid.Empty)
            return;

        foreach (var employeeId in await recipientDirectory.GetDeliveryViewersAsync(
                     departmentId,
                     cancellationToken))
        {
            await NotifyCoreAsync(
                departmentId,
                employeeId,
                notification.ActorEmployeeId,
                copy.Type,
                copy.Severity,
                copy.Title,
                copy.Message,
                DeliveryWorkspaceRoute,
                copy.DeduplicationKey,
                cancellationToken);
        }
    }

    /// <summary>
    /// Recovery tells the requisition creator and the processing department.
    /// The creator must still be able to view the committed requisition.
    /// </summary>
    private async Task NotifyRecoveredAsync(
        Requisition requisition,
        DeliveryNotification notification,
        CancellationToken cancellationToken)
    {
        var copy = GetCopy(requisition, notification);

        await NotifyRequisitionViewerAsync(
            requisition,
            requisition.RequestedByEmployeeId,
            notification.ActorEmployeeId,
            copy,
            cancellationToken);

        var processingDepartmentId =
            await processingDepartmentDirectory.GetProcessingDepartmentIdAsync(cancellationToken);

        if (processingDepartmentId is not Guid departmentId || departmentId == Guid.Empty)
            return;

        foreach (var employeeId in await recipientDirectory.GetDeliveryViewersAsync(
                     departmentId,
                     cancellationToken))
        {
            await NotifyCoreAsync(
                departmentId,
                employeeId,
                notification.ActorEmployeeId,
                copy.Type,
                copy.Severity,
                copy.Title,
                copy.Message,
                DeliveryWorkspaceRoute,
                copy.DeduplicationKey,
                cancellationToken);
        }
    }

    private async Task NotifyRequisitionViewerAsync(
        Requisition requisition,
        Guid employeeId,
        Guid actorEmployeeId,
        NotificationCopy copy,
        CancellationToken cancellationToken)
    {
        if (employeeId == Guid.Empty || employeeId == actorEmployeeId)
            return;

        // Never notify someone who cannot currently read the requisition.
        if (!await recipientDirectory.CanViewRequisitionAsync(
                employeeId,
                requisition.DepartmentId,
                cancellationToken))
            return;

        await NotifyCoreAsync(
            requisition.DepartmentId,
            employeeId,
            actorEmployeeId,
            copy.Type,
            copy.Severity,
            copy.Title,
            copy.Message,
            RequisitionRoute(requisition),
            copy.DeduplicationKey,
            cancellationToken);
    }

    private async Task NotifyCoreAsync(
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
            return;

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
            // The delivery state is already committed. Notification delivery
            // must never turn a successful operation into an error.
            logger?.LogWarning(
                exception,
                "Failed to create {NotificationType} notification for employee {EmployeeId}.",
                type,
                recipientEmployeeId);
        }
    }

    private static NotificationCopy GetCopy(
        Requisition requisition,
        DeliveryNotification notification)
    {
        var deliveryNumber = string.IsNullOrWhiteSpace(notification.DeliveryNumber)
            ? notification.DeliveryId.ToString()
            : notification.DeliveryNumber.Trim();
        var requisitionNumber = requisition.RequisitionNumber;
        var deliveryKey = $"delivery:{notification.DeliveryId:N}";

        return notification.Kind switch
        {
            DeliveryNotificationKind.Created => new NotificationCopy(
                NotificationType.DeliveryCreated,
                NotificationSeverity.Standard,
                "Delivery created",
                $"Delivery {deliveryNumber} was created for requisition {requisitionNumber} and is being prepared.",
                $"{deliveryKey}:created"),

            DeliveryNotificationKind.PreparationStarted => new NotificationCopy(
                NotificationType.DeliveryPreparationStarted,
                NotificationSeverity.Standard,
                "Delivery preparation started",
                $"Preparation started for delivery {deliveryNumber} for requisition {requisitionNumber}.",
                $"{deliveryKey}:preparation-started"),

            DeliveryNotificationKind.ReadyForDispatch => new NotificationCopy(
                NotificationType.DeliveryReadyForDispatch,
                NotificationSeverity.Standard,
                "Delivery ready for dispatch",
                $"Delivery {deliveryNumber} for requisition {requisitionNumber} is ready for dispatch.",
                $"{deliveryKey}:ready-for-dispatch"),

            DeliveryNotificationKind.Dispatched => new NotificationCopy(
                NotificationType.DeliveryDispatched,
                NotificationSeverity.Standard,
                "Delivery dispatched",
                $"Delivery {deliveryNumber} for requisition {requisitionNumber} has been dispatched.",
                $"{deliveryKey}:dispatched"),

            DeliveryNotificationKind.RequisitionFulfilled => new NotificationCopy(
                NotificationType.RequisitionFulfilledByDelivery,
                NotificationSeverity.Standard,
                "Requisition fulfilled",
                $"Requisition {requisitionNumber} is now fulfilled after delivery {deliveryNumber} was dispatched.",
                $"requisition:{requisition.Id:N}:fulfilled-by-delivery:{notification.DeliveryId:N}"),

            DeliveryNotificationKind.Cancelled => new NotificationCopy(
                NotificationType.DeliveryCancelled,
                NotificationSeverity.Standard,
                "Delivery cancelled",
                string.IsNullOrWhiteSpace(notification.Detail)
                    ? $"Delivery {deliveryNumber} for requisition {requisitionNumber} was cancelled."
                    : $"Delivery {deliveryNumber} for requisition {requisitionNumber} was cancelled: {notification.Detail.Trim()}",
                $"{deliveryKey}:cancelled"),

            DeliveryNotificationKind.FulfillmentRecovered => new NotificationCopy(
                NotificationType.DeliveryFulfillmentRecovered,
                NotificationSeverity.Standard,
                "Requisition fulfillment recovered",
                $"Requisition {requisitionNumber} was marked fulfilled while recovering delivery {deliveryNumber}.",
                $"{deliveryKey}:fulfillment-recovered"),

            _ => throw new InvalidOperationException(
                $"Unsupported delivery notification kind '{notification.Kind}'.")
        };
    }

    private static string RequisitionRoute(Requisition requisition) =>
        $"/requisitions/{requisition.Id}";

    private const string DeliveryWorkspaceRoute = "/fulfillment/dispatch";

    private sealed record NotificationCopy(
        NotificationType Type,
        NotificationSeverity Severity,
        string Title,
        string Message,
        string DeduplicationKey);
}
