using Fulfillment.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.Api.Integrations;

public sealed class ReceivingStockReturn(IRequisitionIssuanceReturnService returns) : IReceivingStockReturn
{
    public async Task<WarehouseReturnReference> RestockAsync(Guid issuanceId, Guid requestId, Guid locationId,
        string reason, IReadOnlyDictionary<Guid, decimal> quantitiesByIssuanceItem, CancellationToken token)
    {
        var warehouseReturn = await returns.CreateForDeliveryAsync(issuanceId, new CreateRequisitionIssuanceReturnRequest
        {
            RequestId = requestId,
            Remarks = reason,
            Items = quantitiesByIssuanceItem.Select(line => new CreateRequisitionIssuanceReturnItemRequest
            {
                IssuanceItemId = line.Key, StorageLocationId = locationId, QuantityReturned = line.Value
            }).ToList()
        }, token);

        return new WarehouseReturnReference(warehouseReturn.Id, warehouseReturn.ReferenceNumber);
    }
}
