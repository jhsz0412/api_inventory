using Delivery.Application.Interfaces;
using Inventory.Application.Interfaces;
using Planning.Application.Contracts;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.Api.Integrations;

public sealed class RequisitionItemUsageLookup(
    IRequisitionRepository requisitionRepository,
    IDeliveryRepository deliveryRepository,
    IPpmpRepository ppmpRepository)
    : IInventoryItemUsageLookup
{
    public Task<bool> IsItemOnOpenRequisitionAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        return requisitionRepository.IsInventoryItemOnOpenRequisitionAsync(
            inventoryItemId,
            cancellationToken);
    }

    public async Task<bool> IsItemReferencedByHistoryAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        if (await requisitionRepository.IsInventoryItemReferencedAsync(
                inventoryItemId,
                cancellationToken))
        {
            return true;
        }

        if (await deliveryRepository.IsInventoryItemReferencedAsync(
                inventoryItemId,
                cancellationToken))
        {
            return true;
        }

        return await ppmpRepository.IsInventoryItemReferencedAsync(
            inventoryItemId,
            cancellationToken);
    }
}
