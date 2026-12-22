using BuildingBlocks.Application.Security;
using Inventory.Application.DTOs;
using Inventory.Domain.Entities;
using System.Globalization;

namespace Inventory.Application.Services;

public sealed partial class InventorySpreadsheetService
{
    public async Task<InventorySpreadsheetImportResult> ImportAsync(
        InventoryWorksheet sheet, Stream stream, CancellationToken token)
    {
        var access = await accessContextProvider.GetAsync(token)
            ?? throw new UnauthorizedAccessException("Inventory operations require an authenticated access context.");
        var (name, _, headers) = Definition(sheet);
        var rows = codec.Read(stream, name, headers);
        if (rows.Count == 0)
            throw new ArgumentException("The workbook does not contain any data rows.");

        return await data.ImportInTransactionAsync(async () =>
        {
            var prepare = await PrepareImporterAsync(sheet, access, token);
            var keys = new HashSet<(string, string, string)>();
            var errors = new List<InventorySpreadsheetError>();
            var changes = new List<(int Row, Change Change)>();
            foreach (var source in rows)
            {
                token.ThrowIfCancellationRequested();
                var row = new ImportRow(source, keys);
                try
                {
                    changes.Add((source.Number, await prepare(row)));
                }
                catch (RowException exception)
                {
                    errors.Add(new(source.Number, exception.Column, exception.Message));
                }
            }

            if (errors.Count > 0)
                return new(rows.Count, 0, 0, 0, errors);

            var created = 0;
            var updated = 0;
            foreach (var (row, change) in changes)
            {
                if (change.Apply is null)
                    continue;

                try
                {
                    await change.Apply();
                }
                catch (Exception exception) when (
                    exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
                {
                    return new(rows.Count, 0, 0, 0, [new(row, change.Column, exception.Message)]);
                }

                if (change.IsNew)
                    created++;
                else
                    updated++;
            }

            return new(rows.Count, created, updated, rows.Count - created - updated, []);
        }, token);
    }

    private async Task<Func<ImportRow, Task<Change>>> PrepareImporterAsync(
        InventoryWorksheet sheet, AccessContext access, CancellationToken token)
    {
        switch (sheet)
        {
            case InventoryWorksheet.Categories:
                var categories = (await inventory.GetCategoriesAsync(token)).ToLookup(x => x.Code, StringComparer.OrdinalIgnoreCase);
                return row => Task.FromResult(PrepareCategory(row, categories, token));
            case InventoryWorksheet.UnitsOfMeasure:
                var units = (await inventory.GetUnitsOfMeasureAsync(token)).ToLookup(x => x.Code, StringComparer.OrdinalIgnoreCase);
                return row => Task.FromResult(PrepareUnit(row, units, token));
            case InventoryWorksheet.Warehouses:
                var warehouses = (await inventory.GetWarehousesAsync(token)).ToLookup(x => x.Code, StringComparer.OrdinalIgnoreCase);
                return row => Task.FromResult(PrepareWarehouse(row, warehouses, token));
            case InventoryWorksheet.StorageLocations:
                var storage = await LoadStorageAsync(token);
                return row => Task.FromResult(PrepareLocation(row, storage, access, token));
            case InventoryWorksheet.Items:
                var catalog = await LoadItemCatalogAsync(token);
                return row => Task.FromResult(PrepareItem(row, catalog, access, token));
            case InventoryWorksheet.Stock:
                return await PrepareStockImporterAsync(token);
            default:
                throw new ArgumentOutOfRangeException(nameof(sheet));
        }
    }

    private Change PrepareCategory(
        ImportRow row, ILookup<string, InventoryCategory> categories, CancellationToken token)
    {
        const string column = "Category Code";
        var code = row.Code(column, 30);
        row.Unique(column, code);
        var existing = Find(categories[code], column);
        var name = row.Required("Name", 100);
        var description = row.Text("Description", 500);
        row.PreserveStatus(existing?.IsActive ?? true);

        if (existing is null)
            return new(column, true, () => inventory.CreateCategoryAsync(new(code, name, description), token));

        return existing.Name == name && existing.Description == description
            ? Change.Unchanged
            : new("Name", false, () => inventory.UpdateCategoryAsync(existing.Id, new(name, description), token));
    }

    private Change PrepareUnit(ImportRow row, ILookup<string, UnitOfMeasure> units, CancellationToken token)
    {
        const string column = "Unit Code";
        var code = row.Code(column, 20);
        row.Unique(column, code);
        var existing = Find(units[code], column);
        var name = row.Required("Name", 100);
        row.PreserveStatus(existing?.IsActive ?? true);

        if (existing is null)
            return new(column, true, () => inventory.CreateUnitOfMeasureAsync(new(code, name), token));

        return existing.Name == name
            ? Change.Unchanged
            : new("Name", false, () => inventory.UpdateUnitOfMeasureAsync(existing.Id, new(name), token));
    }

    private Change PrepareWarehouse(
        ImportRow row, ILookup<string, Warehouse> warehouses, CancellationToken token)
    {
        const string column = "Warehouse Code";
        var code = row.Code(column, 30);
        row.Unique(column, code);
        var existing = Find(warehouses[code], column);
        var name = row.Required("Name", 150);
        var description = row.Text("Description", 500);
        var active = row.Status(existing?.IsActive ?? true);
        var changeDetails = existing is not null && (existing.Name != name || existing.Description != description);

        return CatalogChange(column, existing?.Id, existing?.IsActive ?? true, active, changeDetails,
            async () => (await inventory.CreateWarehouseAsync(new(code, name, description), token)).Id,
            id => inventory.UpdateWarehouseAsync(id, new(name, description), token),
            id => inventory.SetWarehouseActiveStatusAsync(id, active, token));
    }

    private Change PrepareLocation(ImportRow row, StorageCatalog storage, AccessContext access, CancellationToken token)
    {
        const string warehouseColumn = "Warehouse Code";
        const string column = "Storage Location Code";
        var warehouseCode = row.Code(warehouseColumn, 30);
        var code = row.Code(column, 30);
        row.Unique(column, warehouseCode, code);
        var warehouse = Require(storage.WarehouseByCode[warehouseCode], warehouseColumn, warehouseCode);
        var existing = Find(storage.LocationByWarehouseAndCode[(warehouse.Id, code)], column);
        var name = row.Required("Name", 150);
        var description = row.Text("Description", 500);
        var current = existing?.IsActive ?? true;
        var active = row.Status(current);
        if ((existing is null || (active && !current)) && !warehouse.IsActive)
            throw new RowException(warehouseColumn, "The warehouse is inactive.");
        if (current != active && !access.HasPermission("inventory.storage-locations.manage"))
            throw new RowException("Status", "You do not have permission to change storage location status.");

        var changeDetails = existing is not null && (existing.Name != name || existing.Description != description);
        return CatalogChange(column, existing?.Id, current, active, changeDetails,
            async () => (await inventory.CreateStorageLocationAsync(new(warehouse.Id, code, name, description), token)).Id,
            id => inventory.UpdateStorageLocationAsync(id, new(name, description), token),
            id => inventory.SetStorageLocationActiveStatusAsync(id, active, token));
    }

    private Change PrepareItem(ImportRow row, ItemCatalog catalog, AccessContext access, CancellationToken token)
    {
        const string column = "Item Code";
        const string categoryColumn = "Category Code";
        const string unitColumn = "Unit Code";
        var code = row.Code(column, 50);
        row.Unique(column, code);
        var existing = Find(catalog.ItemByCode[code], column);
        var categoryCode = row.Code(categoryColumn, 30);
        var unitCode = row.Code(unitColumn, 20);
        var category = Require(catalog.CategoryByCode[categoryCode], categoryColumn, categoryCode);
        var unit = Require(catalog.UnitByCode[unitCode], unitColumn, unitCode);
        var name = row.Required("Name", 200);
        var description = row.Text("Description", 1000);
        var reorderLevel = row.Number("Reorder Level");
        var current = existing?.IsActive ?? true;
        var active = row.Status(current);

        if (!category.IsActive && (existing?.CategoryId != category.Id || (active && !current)))
            throw new RowException(categoryColumn, "The category is inactive.");
        if (!unit.IsActive && (existing?.UnitOfMeasureId != unit.Id || (active && !current)))
            throw new RowException(unitColumn, "The unit of measure is inactive.");
        if (current != active && !access.HasPermission(active ? "inventory.items.restore" : "inventory.items.delete"))
            throw new RowException("Status", "You do not have permission to change item status.");

        var changeDetails = existing is not null && (existing.Name != name || existing.Description != description ||
            existing.CategoryId != category.Id || existing.UnitOfMeasureId != unit.Id || existing.ReorderLevel != reorderLevel);

        return CatalogChange(column, existing?.Id, current, active, changeDetails,
            async () => (await inventory.CreateItemAsync(new(code, name, category.Id, unit.Id, description, reorderLevel), token)).Id,
            id => inventory.UpdateItemAsync(id, new(name, category.Id, unit.Id, description, reorderLevel), token),
            id => active ? inventory.RestoreItemAsync(id, token) : inventory.DeactivateItemAsync(id, token));
    }

    private static Change CatalogChange(
        string codeColumn, Guid? existingId, bool current, bool active, bool changeDetails,
        Func<Task<Guid>> create, Func<Guid, Task> update, Func<Guid, Task> changeStatus)
    {
        if (existingId is not null && !changeDetails && current == active)
            return Change.Unchanged;

        return new(current != active ? "Status" : codeColumn, existingId is null, async () =>
        {
            var id = existingId ?? await create();
            if (changeDetails)
                await update(id);
            if (current != active)
                await changeStatus(id);
        });
    }

    private async Task<ItemCatalog> LoadItemCatalogAsync(CancellationToken token) => new(
        await inventory.GetItemsAsync(token),
        await inventory.GetCategoriesAsync(token),
        await inventory.GetUnitsOfMeasureAsync(token));

    private async Task<StorageCatalog> LoadStorageAsync(CancellationToken token) => new(
        await inventory.GetWarehousesAsync(token),
        await inventory.GetStorageLocationsAsync(null, token));

    private static T? Find<T>(IEnumerable<T> matches, string column) where T : class
    {
        var candidates = matches.Take(2).ToArray();
        if (candidates.Length > 1)
            throw new RowException(column, "This code matches more than one record.");
        return candidates.SingleOrDefault();
    }

    private static T Require<T>(IEnumerable<T> matches, string column, string code) where T : class =>
        Find(matches, column) ?? throw new RowException(column, $"Code '{code}' was not found.");

    private sealed class ItemCatalog(
        IReadOnlyCollection<InventoryItem> items,
        IReadOnlyCollection<InventoryCategory> categories,
        IReadOnlyCollection<UnitOfMeasure> units)
    {
        public IReadOnlyCollection<InventoryItem> Items { get; } = items;
        public IReadOnlyCollection<InventoryCategory> Categories { get; } = categories;
        public IReadOnlyCollection<UnitOfMeasure> Units { get; } = units;
        public ILookup<string, InventoryItem> ItemByCode { get; } =
            items.ToLookup(value => value.ItemCode, StringComparer.OrdinalIgnoreCase);
        public ILookup<string, InventoryCategory> CategoryByCode { get; } =
            categories.ToLookup(value => value.Code, StringComparer.OrdinalIgnoreCase);
        public ILookup<string, UnitOfMeasure> UnitByCode { get; } =
            units.ToLookup(value => value.Code, StringComparer.OrdinalIgnoreCase);
    }

    private sealed class StorageCatalog(
        IReadOnlyCollection<Warehouse> warehouses, IReadOnlyCollection<StorageLocation> locations)
    {
        public IReadOnlyCollection<Warehouse> Warehouses { get; } = warehouses;
        public IReadOnlyCollection<StorageLocation> Locations { get; } = locations;
        public ILookup<string, Warehouse> WarehouseByCode { get; } =
            warehouses.ToLookup(value => value.Code, StringComparer.OrdinalIgnoreCase);
        public ILookup<(Guid, string), StorageLocation> LocationByWarehouseAndCode { get; } =
            locations.ToLookup(value => (value.WarehouseId, value.Code.ToUpperInvariant()));
    }

    private sealed record Change(string Column, bool IsNew, Func<Task>? Apply)
    {
        public static readonly Change Unchanged = new(string.Empty, false, null);
    }

    private sealed class ImportRow(
        InventorySpreadsheetRow row,
        HashSet<(string, string, string)> keys)
    {
        public string Code(string column, int maximum) => Required(column, maximum).ToUpperInvariant();

        public string? Text(string column, int maximum)
        {
            var value = row.Cells.GetValueOrDefault(column);
            if (value?.Length > maximum)
                throw new RowException(column, $"Enter at most {maximum} characters.");
            return value;
        }

        public string Required(string column, int maximum) =>
            Text(column, maximum) ?? throw new RowException(column, "This value is required.");

        public decimal Number(string column)
        {
            if (!decimal.TryParse(row.Cells.GetValueOrDefault(column), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var number) ||
                number < 0m || number >= 100_000_000_000_000m || decimal.Round(number, 4) != number)
            {
                throw new RowException(column,
                    "Enter a non-negative number with at most 14 whole digits and four decimal places.");
            }

            return number;
        }

        public void Unique(string column, string first, string second = "", string third = "")
        {
            if (!keys.Add((first, second, third)))
                throw new RowException(column, "This code or combination appears more than once in the workbook.");
        }

        public bool Status(bool fallback) => row.Cells.GetValueOrDefault("Status")?.ToLowerInvariant() switch
        {
            null => fallback,
            "active" => true,
            "inactive" => false,
            _ => throw new RowException("Status", "Status must be Active or Inactive.")
        };

        public void PreserveStatus(bool current)
        {
            if (Status(current) != current)
                throw new RowException("Status", "Status is read-only on this worksheet.");
        }
    }

    private sealed class RowException(string column, string message) : Exception(message)
    {
        public string Column { get; } = column;
    }
}
