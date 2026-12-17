namespace Inventory.Application.DTOs;

public sealed record CreateStockRequest(
    Guid InventoryItemId,
    Guid StorageLocationId,
    decimal QuantityOnHand,
    decimal ReorderLevel,
    string? Remarks = null);
