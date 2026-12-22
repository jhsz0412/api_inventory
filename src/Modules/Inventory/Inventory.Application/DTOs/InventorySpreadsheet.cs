namespace Inventory.Application.DTOs;

public enum InventoryWorksheet
{
    Items,
    Categories,
    UnitsOfMeasure,
    Warehouses,
    StorageLocations,
    Stock
}

public sealed record InventorySpreadsheetRow(
    int Number,
    IReadOnlyDictionary<string, string> Cells);

public sealed record InventorySpreadsheetError(int RowNumber, string Column, string Message);

public sealed record InventorySpreadsheetImportResult(
    int TotalRows,
    int Created,
    int Updated,
    int Unchanged,
    IReadOnlyList<InventorySpreadsheetError> Errors);

public sealed record InventorySpreadsheetExport(
    byte[] Content,
    string FileName);

public sealed record InventorySpreadsheetFilters(
    string? Search,
    string? Status,
    string? WarehouseCode);
