namespace Inventory.Application.DTOs;

public sealed record InventoryStockCardMovementResponse(
    DateTime TransactionDateUtc,
    string? ReferenceNumber,
    string TransactionType,
    string? Department,
    decimal ReceiptQuantity,
    decimal IssuanceQuantity,
    decimal AdjustmentQuantity,
    decimal RunningBalance,
    string? Remarks)
{
}
