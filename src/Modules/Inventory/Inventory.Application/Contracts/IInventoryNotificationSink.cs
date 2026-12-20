namespace Inventory.Application.Contracts;

/// <summary>
/// Inventory moments that are worth telling an authorized user about. Routine
/// stock receiving and issuing stay silent unless they cross a stock warning
/// threshold, and every event is raised only after the stock change commits.
/// </summary>
public enum InventoryNotificationKind
{
    /// <summary>Stock dropped to or below the item's reorder level.</summary>
    LowStock = 1,

    /// <summary>Stock dropped to zero on hand.</summary>
    OutOfStock = 2,

    /// <summary>Stock was moved between two storage locations.</summary>
    StockTransferCompleted = 3,

    /// <summary>A physical-count adjustment changed a location balance.</summary>
    StockAdjustmentCompleted = 4
}

/// <summary>
/// Immutable facts an inventory notification needs. The Inventory module states
/// what happened; the API host decides who is authorized to be told, how the
/// notification reads, and which route it opens. Numeric fields not relevant to
/// a particular kind remain null.
/// </summary>
public sealed record InventoryNotification(
    InventoryNotificationKind Kind,
    Guid EventId,
    Guid InventoryItemId,
    string ItemCode,
    string ItemName,
    Guid ActorEmployeeId,
    decimal? QuantityOnHand = null,
    decimal? ReorderLevel = null,
    decimal? QuantityChanged = null,
    decimal? PreviousQuantity = null,
    decimal? NewQuantity = null,
    string? StorageLocation = null,
    string? SourceLocation = null,
    string? DestinationLocation = null,
    string? ReferenceNumber = null,
    string? Detail = null);

/// <summary>
/// Cross-module port implemented in the API host. Inventory never references
/// the Notifications module directly, and a notification failure can never fail
/// a stock operation that has already committed.
/// </summary>
public interface IInventoryNotificationSink
{
    Task NotifyAsync(
        InventoryNotification notification,
        CancellationToken cancellationToken = default);
}
