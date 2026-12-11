namespace Inventory.Application.Interfaces;

public interface IInventoryItemUsageLookup
{
    Task<bool> IsItemOnOpenRequisitionAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns true when any requisition, delivery, or PPMP record still
    /// references the inventory item. Permanent deletion must be blocked in
    /// that case so historical documents keep a resolvable item reference.
    /// </summary>
    Task<bool> IsItemReferencedByHistoryAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default);
}
