using Delivery.Application.DTOs;
using Delivery.Application.Interfaces;
using Requisitions.Application.Interfaces;
using Delivery.Domain.Enums;

namespace InventoryManagement.Api.Integrations;

public sealed class DeliveryDispatchService : IDeliveryDispatchWorkflow
{
    private readonly IDeliveryService _deliveryService;
    private readonly IRequisitionService _requisitionService;
    private readonly IRequisitionIssuanceService _requisitionIssuanceService;

    public DeliveryDispatchService(
        IDeliveryService deliveryService,
        IRequisitionService requisitionService,
        IRequisitionIssuanceService requisitionIssuanceService)
    {
        _deliveryService = deliveryService;
        _requisitionService = requisitionService;
        _requisitionIssuanceService = requisitionIssuanceService;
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

        var requisition =
            await _requisitionService.MarkFulfilledAfterDeliveryAsync(
                delivery.RequisitionId,
                cancellationToken);

        return requisition is not null;
    }
}