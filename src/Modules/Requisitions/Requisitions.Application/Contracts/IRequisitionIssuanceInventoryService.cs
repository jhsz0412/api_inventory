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

    /// <summary>
    /// Receives returned stock at the requested storage locations
    /// through the existing stock receipt operation.
    /// </summary>
    Task ReturnStockAtLocationAsync(
        IReadOnlyCollection<RequisitionIssuanceStockLine> lines,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Issues stock out of the requested storage locations through the
    /// existing location-aware stock issue operation.
    /// </summary>
    Task IssueStockAtLocationAsync(
        IReadOnlyCollection<RequisitionIssuanceStockLine> lines,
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

/// <summary>
/// One stock movement line for returns (receipts) and for negative
/// issuance corrections (compensating issues). Each line produces
/// exactly one stock movement with its own unique reference.
/// </summary>
public sealed record RequisitionIssuanceStockLine(
    Guid InventoryItemId,
    Guid StorageLocationId,
    decimal Quantity,
    string MovementReference,
    string? Remarks);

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
