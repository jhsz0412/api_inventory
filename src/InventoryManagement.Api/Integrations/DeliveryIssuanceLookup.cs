using Delivery.Application.Contracts;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.Api.Integrations;

public sealed class DeliveryIssuanceLookup(
    IRequisitionIssuanceService issuanceService)
    : IDeliveryIssuanceLookup
{
    public async Task<DeliveryIssuanceSource?> GetIssuanceAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default)
    {
        var detail = await issuanceService.GetByIdForIntegrationAsync(
            issuanceId,
            cancellationToken);

        return detail is null
            ? null
            : new DeliveryIssuanceSource(
                detail.Id,
                detail.IssuanceNumber,
                detail.RequisitionId,
                detail.Status,
                detail.Items
                    .Select(item => new DeliveryIssuanceLineSource(
                        item.InventoryItemId,
                        item.StorageLocationId,
                        item.QuantityIssued))
                    .ToArray());
    }
}
