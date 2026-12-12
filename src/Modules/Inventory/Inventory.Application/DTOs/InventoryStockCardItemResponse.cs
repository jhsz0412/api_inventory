namespace Inventory.Application.DTOs;

public sealed record InventoryStockCardItemResponse(
    string StockNumber,
    string ItemCode,
    string Name,
    string? Description,
    string? UnitOfMeasureName,
    decimal ReorderPoint)
{
}
