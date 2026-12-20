using Notifications.Application.Contracts;
using Notifications.Application.DTOs;
using Notifications.Domain.Enums;
using Requisitions.Application.Contracts;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Entities;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Translates issuance, return and correction documents into targeted in-app
/// notifications.
///
/// Only completed business documents raise a notification; the individual stock
/// movements inside a document never do. Recipients are the requisition
/// creator, the requisition recipient, and the processing employee responsible
/// for the original issuance.
/// </summary>
public sealed class RequisitionFulfillmentNotificationDispatcher(
    INotificationService notificationService,
    IRequisitionRepository requisitionRepository,
    ILogger<RequisitionFulfillmentNotificationDispatcher>? logger = null)
    : IRequisitionFulfillmentNotificationSink
{
    public async Task NotifyAsync(
        RequisitionFulfillmentNotification notification,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        // Without the requisition there is no creator, recipient or route to
        // notify. The business document itself is already committed.
        var requisition = await requisitionRepository.GetByIdAsync(
            notification.RequisitionId,
            cancellationToken);

        if (requisition is null)
            return;

        switch (notification.Kind)
        {
            case RequisitionFulfillmentNotificationKind.PartiallyIssued:
            case RequisitionFulfillmentNotificationKind.FullyIssued:
            case RequisitionFulfillmentNotificationKind.IssuancePosted:
                await NotifyIssuedAsync(requisition, notification, cancellationToken);
                break;

            case RequisitionFulfillmentNotificationKind.IssuanceReturned:
                await NotifyReturnedAsync(requisition, notification, cancellationToken);
                break;

            case RequisitionFulfillmentNotificationKind.IssuanceCorrected:
                await NotifyCorrectedAsync(requisition, notification, cancellationToken);
                break;

            default:
                break;
        }
    }

    /// <summary>
    /// Both the requester and the recipient need to know that stock moved for
    /// their requisition. The type distinguishes a partial issuance from the
    /// issuance that completed the request.
    /// </summary>
    private async Task NotifyIssuedAsync(
        Requisition requisition,
        RequisitionFulfillmentNotification notification,
        CancellationToken cancellationToken)
    {
        var fullyIssued =
            notification.IsFullyFulfilled ||
            requisition.Status == Requisitions.Domain.Enums.RequisitionStatus.Fulfilled;

        var type = fullyIssued
            ? NotificationType.RequisitionFullyIssued
            : NotificationType.RequisitionPartiallyIssued;

        var title = fullyIssued
            ? "Requisition fully issued"
            : "Requisition partially issued";

        var message = fullyIssued
            ? $"Requisition {requisition.RequisitionNumber} has been fully issued " +
              $"under {notification.DocumentNumber}."
            : $"Requisition {requisition.RequisitionNumber} was partially issued " +
              $"under {notification.DocumentNumber}.";

        var deduplicationKey = fullyIssued
            ? $"requisition:{requisition.Id:N}:issuance:{notification.DocumentId:N}:fully-issued"
            : $"requisition:{requisition.Id:N}:issuance:{notification.DocumentId:N}:partially-issued";

        foreach (var employeeId in new[]
                 {
                     requisition.RequestedByEmployeeId,
                     requisition.ReceivedByEmployeeId ?? Guid.Empty
                 })
        {
            await NotifyAsync(
                requisition.DepartmentId,
                employeeId,
                notification.ActorEmployeeId,
                type,
                NotificationSeverity.Standard,
                title,
                message,
                Route(requisition),
                deduplicationKey,
                cancellationToken);
        }
    }

    /// <summary>
    /// A return concerns the requester and the processing employee who issued
    /// the stock in the first place.
    /// </summary>
    private Task NotifyReturnedAsync(
        Requisition requisition,
        RequisitionFulfillmentNotification notification,
        CancellationToken cancellationToken)
    {
        var source = string.IsNullOrWhiteSpace(notification.SourceDocumentNumber)
            ? "the original issuance"
            : notification.SourceDocumentNumber.Trim();

        return NotifyRequisitionPartiesAsync(
            requisition,
            notification,
            NotificationType.RequisitionIssuanceReturned,
            "Issuance returned",
            $"Stock issued under {source} for requisition " +
            $"{requisition.RequisitionNumber} was returned under " +
            $"{notification.DocumentNumber}.",
            $"requisition:{requisition.Id:N}:return:{notification.DocumentId:N}:returned",
            cancellationToken);
    }

    private Task NotifyCorrectedAsync(
        Requisition requisition,
        RequisitionFulfillmentNotification notification,
        CancellationToken cancellationToken)
    {
        var source = string.IsNullOrWhiteSpace(notification.SourceDocumentNumber)
            ? "the original issuance"
            : notification.SourceDocumentNumber.Trim();

        return NotifyRequisitionPartiesAsync(
            requisition,
            notification,
            NotificationType.RequisitionIssuanceCorrected,
            "Issuance corrected",
            $"Issuance {source} for requisition {requisition.RequisitionNumber} " +
            $"was corrected under {notification.DocumentNumber}.",
            $"requisition:{requisition.Id:N}:correction:{notification.DocumentId:N}:corrected",
            cancellationToken);
    }

    /// <summary>
    /// Return and correction notices go to the requester and the processing
    /// employee responsible for the issuance.
    /// </summary>
    private async Task NotifyRequisitionPartiesAsync(
        Requisition requisition,
        RequisitionFulfillmentNotification notification,
        NotificationType type,
        string title,
        string message,
        string deduplicationKey,
        CancellationToken cancellationToken)
    {
        foreach (var employeeId in new[]
                 {
                     requisition.RequestedByEmployeeId,
                     notification.IssuedByEmployeeId ?? Guid.Empty
                 })
        {
            await NotifyAsync(
                requisition.DepartmentId,
                employeeId,
                notification.ActorEmployeeId,
                type,
                NotificationSeverity.Standard,
                title,
                message,
                Route(requisition),
                deduplicationKey,
                cancellationToken);
        }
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
            // The issuance document is already committed. Notification
            // delivery must never turn a successful operation into an error.
            logger?.LogWarning(
                exception,
                "Failed to create {NotificationType} notification for employee {EmployeeId}.",
                type,
                recipientEmployeeId);
        }
    }

    private static string Route(Requisition requisition) =>
        $"/requisitions/{requisition.Id}";
}
