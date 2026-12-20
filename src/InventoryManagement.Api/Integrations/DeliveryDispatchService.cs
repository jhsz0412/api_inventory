using BuildingBlocks.Application.Security;
using Delivery.Application.Contracts;
using Delivery.Application.DTOs;
using Delivery.Application.Interfaces;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Delivery.Domain.Enums;

namespace InventoryManagement.Api.Integrations;

public sealed class DeliveryDispatchService : IDeliveryDispatchWorkflow
{
    private readonly IDeliveryService _deliveryService;
    private readonly IRequisitionService _requisitionService;
    private readonly IRequisitionIssuanceService _requisitionIssuanceService;
    private readonly IDeliveryNotificationSink? _notificationSink;
    private readonly IAccessContextProvider? _accessContextProvider;

    public DeliveryDispatchService(
        IDeliveryService deliveryService,
        IRequisitionService requisitionService,
        IRequisitionIssuanceService requisitionIssuanceService,
        IDeliveryNotificationSink? notificationSink = null,
        IAccessContextProvider? accessContextProvider = null)
    {
        _deliveryService = deliveryService;
        _requisitionService = requisitionService;
        _requisitionIssuanceService = requisitionIssuanceService;
        _notificationSink = notificationSink;
        _accessContextProvider = accessContextProvider;
    }

    public async Task<DeliveryResponse> DispatchAsync(
        Guid deliveryId,
        CancellationToken cancellationToken = default)
    {
        var existingDelivery = await _deliveryService.GetByIdAsync(
            deliveryId,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Delivery '{deliveryId}' was not found.");

        // Fulfillment-linked deliveries reference a formal issuance document
        // that already deducted the stock. Dispatch only changes the delivery
        // status and the requisition was already updated by the issuance.
        if (existingDelivery.IsFulfillmentLinked)
        {
            return await _deliveryService.DispatchAsync(
                deliveryId,
                cancellationToken);
        }

        // An unrelated delivery must not deduct stock that a warehouse
        // issuance already deducted. The delivery dispatch path keeps its
        // existing stock deduction for workflows without an issuance.
        if (await _requisitionIssuanceService.HasIssuedDocumentAsync(
                existingDelivery.RequisitionId,
                cancellationToken))
        {
            throw new InvalidOperationException(
                $"Requisition '{existingDelivery.RequisitionId}' has already " +
                "been issued through a warehouse issuance document. " +
                "Dispatching this delivery would deduct stock twice.");
        }

        var requisitionBeforeDispatch =
            await _requisitionService.GetByIdForIntegrationAsync(
                existingDelivery.RequisitionId,
                cancellationToken);

        var delivery = await _deliveryService.DispatchAsync(
            deliveryId,
            cancellationToken);

        var requisition =
            await _requisitionService.MarkFulfilledAfterDeliveryAsync(
                delivery.RequisitionId,
                cancellationToken);

        if (requisition is null)
        {
            throw new InvalidOperationException(
                $"Delivery {delivery.Id} was dispatched, but requisition " +
                $"{delivery.RequisitionId} was not found. Requisition status " +
                "requires recovery.");
        }

        // Tell the requester only when dispatch actually completed fulfillment.
        // A requisition that was already fulfilled raises nothing new.
        if (!IsFulfilled(requisitionBeforeDispatch) && IsFulfilled(requisition))
        {
            await NotifyAsync(
                DeliveryNotificationKind.RequisitionFulfilled,
                delivery,
                delivery.DispatchedByEmployeeId ?? Guid.Empty,
                detail: null,
                cancellationToken);
        }

        return delivery;
    }

    public async Task<bool> RecoverRequisitionFulfillmentAsync(
        Guid deliveryId,
        CancellationToken cancellationToken = default)
    {
        var delivery = await _deliveryService.GetByIdAsync(
            deliveryId,
            cancellationToken);

        if (delivery is null)
        {
            throw new KeyNotFoundException(
                $"Delivery {deliveryId} was not found.");
        }

        if (delivery.IsFulfillmentLinked)
            throw new InvalidOperationException("Formal issuance already updates requisition fulfillment.");

        if (delivery.Status != DeliveryStatus.Dispatched)
        {
            throw new InvalidOperationException(
                "Only dispatched deliveries can recover requisition fulfillment.");
        }

        var requisitionBeforeRecovery =
            await _requisitionService.GetByIdForIntegrationAsync(
                delivery.RequisitionId,
                cancellationToken);

        var requisition =
            await _requisitionService.MarkFulfilledAfterDeliveryAsync(
                delivery.RequisitionId,
                cancellationToken);

        if (requisition is null)
            return false;

        // Repeated recovery is a no-op and must not replay the notification.
        if (!IsFulfilled(requisitionBeforeRecovery) && IsFulfilled(requisition))
        {
            var actorEmployeeId = Guid.Empty;

            if (_accessContextProvider is not null)
            {
                var access = await _accessContextProvider.GetAsync(cancellationToken);
                actorEmployeeId = access?.EmployeeId ?? Guid.Empty;
            }

            await NotifyAsync(
                DeliveryNotificationKind.FulfillmentRecovered,
                delivery,
                actorEmployeeId,
                detail: null,
                cancellationToken);
        }

        return true;
    }

    private static bool IsFulfilled(RequisitionResponse? requisition) =>
        string.Equals(requisition?.Status, "Fulfilled", StringComparison.OrdinalIgnoreCase);

    private async Task NotifyAsync(
        DeliveryNotificationKind kind,
        DeliveryResponse delivery,
        Guid actorEmployeeId,
        string? detail,
        CancellationToken cancellationToken)
    {
        if (_notificationSink is null)
            return;

        try
        {
            await _notificationSink.NotifyAsync(
                new DeliveryNotification(
                    kind,
                    delivery.Id,
                    delivery.RequisitionId,
                    delivery.DeliveryNumber,
                    actorEmployeeId,
                    detail),
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // The dispatch or recovery is already committed. Notification
            // delivery must never turn a successful operation into an error.
        }
    }
}