namespace Requisitions.Application.Contracts;

/// <summary>
/// Inventory operations required to issue warehouse stock. The API host
/// implements this contract on top of the existing Inventory application
/// service so the Requisitions module never references another module's
/// DbContext or stock-deduction algorithm.
/// </summary>
public interface IRequisitionIssuanceInventoryService
{
    /// <summary>
    /// Verifies active items and storage locations, aggregate/location balance
    /// consistency, and stock sufficiency without changing any data.
    /// </summary>
    Task ValidateAsync(
        RequisitionIssuanceStockContext context,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deducts the issued quantities through the existing location-aware batch
    /// stock-issue operation.
    /// </summary>
    Task IssueAsync(
        RequisitionIssuanceStockContext context,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, RequisitionIssuanceInventoryItemInfo>>
        GetItemsAsync(
            IReadOnlyCollection<Guid> inventoryItemIds,
            CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, RequisitionIssuanceStorageLocationInfo>>
        GetStorageLocationsAsync(
            IReadOnlyCollection<Guid> storageLocationIds,
            CancellationToken cancellationToken = default);
}

public sealed record RequisitionIssuanceStockContext(
    Guid RequisitionId,
    string IssuanceNumber,
    string RequisitionNumber,
    string? Remarks,
    IReadOnlyCollection<RequisitionIssuanceStockItem> Items);

public sealed record RequisitionIssuanceStockItem(
    Guid InventoryItemId,
    Guid StorageLocationId,
    decimal Quantity);

public sealed record RequisitionIssuanceInventoryItemInfo(
    Guid InventoryItemId,
    string StockNumber,
    string Name,
    string UnitOfMeasure,
    bool IsActive);

public sealed record RequisitionIssuanceStorageLocationInfo(
    Guid StorageLocationId,
    string Code,
    string Name,
    string WarehouseCode,
    string WarehouseName,
    bool IsActive);
