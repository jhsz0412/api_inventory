using Delivery.Application.DTOs;
using Delivery.Application.Interfaces;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.Api.Integrations;

public sealed class RequisitionDeliveryLookup : IRequisitionDeliveryLookup
{
    private readonly IRequisitionService _requisitionService;

    public RequisitionDeliveryLookup(IRequisitionService requisitionService)
    {
        _requisitionService = requisitionService;
    }

public async Task<RequisitionDeliverySource?> GetRequisitionAsync(
    Guid requisitionId,
    CancellationToken cancellationToken = default)
    {
        // Delivery preparation is a shared, cross-department workflow. The
        // requisition lookup is a trusted integration read; the Delivery
        // functional permissions decide who may prepare a delivery.
        var requisition = await _requisitionService.GetByIdForIntegrationAsync(
            requisitionId,
            cancellationToken);

        return requisition is null
            ? null
            : new RequisitionDeliverySource(
                requisition.Id,
                requisition.RequisitionNumber,
                requisition.Status,
                requisition.DepartmentId,
                requisition.Items
                    .Select(item => new RequisitionDeliveryItemSource(
                        item.InventoryItemId,
                        item.QuantityRequested))
                    .ToArray());
    }
}
