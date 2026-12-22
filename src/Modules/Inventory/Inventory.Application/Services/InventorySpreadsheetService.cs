using BuildingBlocks.Application.Security;
using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;

namespace Inventory.Application.Services;

public sealed partial class InventorySpreadsheetService(
    IInventoryService inventory,
    IInventorySpreadsheetCodec codec,
    IInventorySpreadsheetData data,
    IAccessContextProvider accessContextProvider)
{
    private static (string Sheet, string Resource, string[] Headers) Definition(InventoryWorksheet sheet) =>
        sheet switch
        {
            InventoryWorksheet.Items => ("Items", "items",
                ["Item Code", "Name", "Category Code", "Unit Code", "Description", "Reorder Level", "Status"]),
            InventoryWorksheet.Categories => ("Categories", "categories",
                ["Category Code", "Name", "Description", "Status"]),
            InventoryWorksheet.UnitsOfMeasure => ("Units of Measure", "units-of-measure",
                ["Unit Code", "Name", "Status"]),
            InventoryWorksheet.Warehouses => ("Warehouses", "warehouses",
                ["Warehouse Code", "Name", "Description", "Status"]),
            InventoryWorksheet.StorageLocations => ("Storage Locations", "storage-locations",
                ["Warehouse Code", "Storage Location Code", "Name", "Description", "Status"]),
            InventoryWorksheet.Stock => ("Stock Management", "stock",
                ["Item Code", "Category Code", "Unit Code", "Warehouse Code", "Storage Location Code",
                    "Quantity On Hand", "Reorder Level", "Remarks"]),
            _ => throw new ArgumentOutOfRangeException(nameof(sheet))
        };

    public InventorySpreadsheetExport CreateTemplate(InventoryWorksheet sheet)
    {
        var (name, resource, headers) = Definition(sheet);
        return new(codec.Write(name, headers, []), $"{resource}-import-template.xlsx");
    }

    public async Task<InventorySpreadsheetExport> ExportAsync(
        InventoryWorksheet sheet,
        InventorySpreadsheetFilters filters,
        CancellationToken cancellationToken)
    {
        var (name, resource, headers) = Definition(sheet);
        var search = filters.Search?.Trim() ?? string.Empty;
        var status = filters.Status?.Trim().ToLowerInvariant();
        var fileFilter = string.IsNullOrEmpty(status) ? "all" : status;
        IEnumerable<object?[]> rows;

        if (sheet == InventoryWorksheet.Stock)
        {
            var summaries = await inventory.GetStockBalanceSummariesAsync(
                null, fileFilter == "all" ? null : status, cancellationToken);
            fileFilter = fileFilter.Replace("-", "").Replace("_", "").Replace(" ", "") switch
            {
                "instock" => "in-stock",
                "lowstock" => "low-stock",
                "outofstock" => "out-of-stock",
                _ => "all"
            };
            rows = await ExportStockAsync(summaries.Where(summary =>
                Matches(search, summary.ItemCode, summary.ItemName)), cancellationToken);
        }
        else
        {
            var active = fileFilter switch
            {
                "active" => (bool?)true,
                "inactive" => false,
                "all" => null,
                _ => throw new ArgumentException("Status must be active, inactive, or all.")
            };
            rows = await ExportCatalogAsync(sheet, filters.WarehouseCode, search, active, cancellationToken);
        }

        return new(codec.Write(name, headers, rows), FormattableString.Invariant(
            $"{resource}-{fileFilter}-{DateTime.UtcNow:MM-dd-yyyy}.xlsx"));
    }

    private async Task<IEnumerable<object?[]>> ExportCatalogAsync(
        InventoryWorksheet sheet, string? warehouseCode, string search, bool? active, CancellationToken token)
    {
        bool MatchesStatus(bool status) => active is null || status == active;
        switch (sheet)
        {
            case InventoryWorksheet.Items:
                var categories = (await inventory.GetCategoriesAsync(token)).ToDictionary(value => value.Id);
                var units = (await inventory.GetUnitsOfMeasureAsync(token)).ToDictionary(value => value.Id);
                var items = await inventory.GetItemsAsync(token);
                return items.Where(item => MatchesStatus(item.IsActive) &&
                        Matches(search, item.ItemCode, item.StockNumber, item.Name, item.Description,
                            categories[item.CategoryId].Code, categories[item.CategoryId].Name,
                            units[item.UnitOfMeasureId].Code, units[item.UnitOfMeasureId].Name))
                    .Select(item => new object?[] { item.ItemCode, item.Name,
                        categories[item.CategoryId].Code, units[item.UnitOfMeasureId].Code,
                        item.Description, item.ReorderLevel, StatusText(item.IsActive) });
            case InventoryWorksheet.Categories:
                return (await inventory.GetCategoriesAsync(token))
                    .Where(entry => MatchesStatus(entry.IsActive) && Matches(search, entry.Code, entry.Name, entry.Description))
                    .Select(entry => new object?[] { entry.Code, entry.Name, entry.Description, StatusText(entry.IsActive) });
            case InventoryWorksheet.UnitsOfMeasure:
                return (await inventory.GetUnitsOfMeasureAsync(token))
                    .Where(entry => MatchesStatus(entry.IsActive) && Matches(search, entry.Code, entry.Name))
                    .Select(entry => new object?[] { entry.Code, entry.Name, StatusText(entry.IsActive) });
            case InventoryWorksheet.Warehouses:
                return (await inventory.GetWarehousesAsync(token))
                    .Where(entry => MatchesStatus(entry.IsActive) && Matches(search, entry.Code, entry.Name, entry.Description))
                    .Select(entry => new object?[] { entry.Code, entry.Name, entry.Description, StatusText(entry.IsActive) });
            case InventoryWorksheet.StorageLocations:
                var warehouses = (await inventory.GetWarehousesAsync(token)).ToDictionary(value => value.Id);
                Guid? warehouseId = null;
                if (!string.IsNullOrWhiteSpace(warehouseCode))
                {
                    warehouseId = warehouses.Values.FirstOrDefault(entry =>
                        CodesEqual(entry.Code, warehouseCode.Trim()))?.Id
                        ?? throw new ArgumentException($"Warehouse code '{warehouseCode}' was not found.");
                }

                return (await inventory.GetStorageLocationsAsync(warehouseId, token))
                    .Where(entry => MatchesStatus(entry.IsActive) && Matches(search, entry.Code, entry.Name))
                    .Select(entry => new object?[] { warehouses[entry.WarehouseId].Code, entry.Code,
                        entry.Name, entry.Description, StatusText(entry.IsActive) });
            default:
                throw new ArgumentOutOfRangeException(nameof(sheet));
        }
    }

    private async Task<IEnumerable<object?[]>> ExportStockAsync(
        IEnumerable<InventoryStockBalanceSummaryResponse> summaries, CancellationToken token)
    {
        var catalog = await LoadItemCatalogAsync(token);
        var storage = await LoadStorageAsync(token);
        var locations = storage.Locations.ToDictionary(value => value.Id);
        var warehouses = storage.Warehouses.ToDictionary(value => value.Id);
        var balances = (await data.GetLocationBalancesAsync(token)).ToLookup(value => value.InventoryItemId);
        var items = catalog.Items.ToDictionary(value => value.Id);
        var categories = catalog.Categories.ToDictionary(value => value.Id);
        var units = catalog.Units.ToDictionary(value => value.Id);
        var rows = new List<object?[]>();

        foreach (var summary in summaries)
        {
            var item = items[summary.InventoryItemId];
            var category = categories[item.CategoryId].Code;
            var unit = units[item.UnitOfMeasureId].Code;
            if (!balances[item.Id].Any())
            {
                rows.Add([item.ItemCode, category, unit, null, null, summary.QuantityOnHand, summary.ReorderLevel, null]);
                continue;
            }

            foreach (var balance in balances[item.Id])
            {
                var location = locations[balance.StorageLocationId];
                rows.Add([item.ItemCode, category, unit, warehouses[location.WarehouseId].Code,
                    location.Code, balance.QuantityOnHand, summary.ReorderLevel, null]);
            }
        }

        return rows;
    }

    private static bool Matches(string search, params string?[] values) =>
        search.Length == 0 || values.Any(value => value?.Contains(search, StringComparison.OrdinalIgnoreCase) == true);

    private static bool CodesEqual(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static string StatusText(bool active) => active ? "Active" : "Inactive";
}
