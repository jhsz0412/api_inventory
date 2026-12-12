namespace Inventory.Application.DTOs;

public sealed record InventoryStockCardResponse(
    InventoryStockCardItemResponse Item,
    int Page,
    int PageSize,
    int TotalCount,
    IReadOnlyCollection<InventoryStockCardMovementResponse> Items)
{
}
