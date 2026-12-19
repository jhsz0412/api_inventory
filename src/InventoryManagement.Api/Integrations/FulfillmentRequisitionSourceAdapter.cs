using Fulfillment.Application.Contracts;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.Api.Integrations;

public sealed class FulfillmentRequisitionSourceAdapter(
    IRequisitionService requisitionService)
    : IFulfillmentRequisitionSource
{
    private static readonly string[] ApprovedStatuses =
        ["Approved", "FulfillmentInProgress"];

    public async Task<IReadOnlyCollection<FulfillmentRequisitionSource>>
        GetApprovedRequisitionsAsync(CancellationToken cancellationToken = default)
    {
        var requisitions = await requisitionService.GetAllForIntegrationAsync(
            cancellationToken);

        return requisitions
            .Where(requisition => ApprovedStatuses.Contains(
                requisition.Status,
                StringComparer.OrdinalIgnoreCase))
            .Select(Map)
            .ToArray();
    }

    public async Task<FulfillmentRequisitionSource?> GetRequisitionAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await requisitionService.GetByIdForIntegrationAsync(
            requisitionId,
            cancellationToken);

        return requisition is null ? null : Map(requisition);
    }

    private static FulfillmentRequisitionSource Map(
        Requisitions.Application.DTOs.RequisitionResponse requisition)
    {
        return new FulfillmentRequisitionSource(
            requisition.Id,
            requisition.RequisitionNumber,
            requisition.Status,
            requisition.DepartmentId,
            requisition.RequestedByEmployeeId,
            requisition.RequestedAtUtc,
            requisition.Purpose,
            requisition.Items
                .Select(item => new FulfillmentRequisitionItemSource(
                    item.Id,
                    item.InventoryItemId,
                    item.QuantityRequested,
                    item.FulfilledQuantity))
                .ToArray(),
            requisition.ReceivedByEmployeeId);
    }
}
