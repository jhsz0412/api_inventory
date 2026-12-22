namespace Inventory.Application.DTOs;

public sealed record InventoryStockBalanceSummaryResponse(
    Guid InventoryItemId,
    string ItemCode,
    string StockNumber,
    string ItemName,
    decimal QuantityOnHand,
    decimal ReorderLevel,
    bool IsActive,
    DateTime? LastUpdatedUtc)
{
    public string Status => QuantityOnHand <= 0
        ? InventoryStockStatuses.OutOfStock
        : ReorderLevel > 0 && QuantityOnHand <= ReorderLevel
            ? InventoryStockStatuses.LowStock
            : InventoryStockStatuses.InStock;
}

public static class InventoryStockStatuses
{
    public const string InStock = "InStock";

    public const string LowStock = "LowStock";

    public const string OutOfStock = "OutOfStock";
}
