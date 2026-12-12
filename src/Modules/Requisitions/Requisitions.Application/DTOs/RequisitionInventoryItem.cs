namespace Requisitions.Application.DTOs;

public sealed record RequisitionInventoryItem(
    string ItemCode,
    string StockNumber,
    string Name,
    string UnitOfMeasureCode,
    string UnitOfMeasure,
    bool IsActive);
