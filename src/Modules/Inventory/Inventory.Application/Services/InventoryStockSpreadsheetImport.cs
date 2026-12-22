using Inventory.Application.DTOs;

namespace Inventory.Application.Services;

public sealed partial class InventorySpreadsheetService
{
    private async Task<Func<ImportRow, Task<Change>>> PrepareStockImporterAsync(CancellationToken token)
    {
        var catalog = await LoadItemCatalogAsync(token);
        var storage = await LoadStorageAsync(token);
        var summaries = (await inventory.GetStockBalanceSummariesAsync(null, null, token))
            .ToDictionary(summary => summary.InventoryItemId);
        var balances = (await data.GetLocationBalancesAsync(token)).ToLookup(balance => balance.InventoryItemId);
        var newStockItems = new HashSet<Guid>();

        return async row =>
        {
            const string itemColumn = "Item Code";
            const string categoryColumn = "Category Code";
            const string unitColumn = "Unit Code";
            const string warehouseColumn = "Warehouse Code";
            const string locationColumn = "Storage Location Code";
            const string quantityColumn = "Quantity On Hand";
            const string reorderColumn = "Reorder Level";

            var code = row.Code(itemColumn, 50);
            var item = Require(catalog.ItemByCode[code], itemColumn, code);
            var categoryCode = row.Code(categoryColumn, 30);
            var unitCode = row.Code(unitColumn, 20);
            if (Require(catalog.CategoryByCode[categoryCode], categoryColumn, categoryCode).Id != item.CategoryId)
                throw new RowException(categoryColumn, "This code does not match the item's category.");
            if (Require(catalog.UnitByCode[unitCode], unitColumn, unitCode).Id != item.UnitOfMeasureId)
                throw new RowException(unitColumn, "This code does not match the item's unit of measure.");

            var quantity = row.Number(quantityColumn);
            var reorderLevel = row.Number(reorderColumn);
            var remarks = row.Text("Remarks", 500);
            var summary = summaries[item.Id];
            var warehouseCode = row.Text(warehouseColumn, 30);
            var locationCode = row.Text(locationColumn, 30);

            if (warehouseCode is null && locationCode is null && quantity == 0m &&
                summary.QuantityOnHand == 0m && !balances[item.Id].Any())
            {
                row.Unique(itemColumn, code);
                if (summary.ReorderLevel != reorderLevel)
                    throw new RowException(reorderColumn, "Change the reorder level on the Items page.");
                return Change.Unchanged;
            }

            warehouseCode = row.Code(warehouseColumn, 30);
            locationCode = row.Code(locationColumn, 30);
            row.Unique(locationColumn, code, warehouseCode, locationCode);
            var warehouse = Require(storage.WarehouseByCode[warehouseCode], warehouseColumn, warehouseCode);
            var location = Require(storage.LocationByWarehouseAndCode[(warehouse.Id, locationCode)],
                locationColumn, locationCode);
            var existingLocation = balances[item.Id].SingleOrDefault(balance => balance.StorageLocationId == location.Id);
            if (existingLocation?.QuantityOnHand == quantity)
            {
                if (summary.ReorderLevel != reorderLevel)
                    throw new RowException(reorderColumn, "Change the reorder level on the Items page.");
                return Change.Unchanged;
            }

            if (quantity <= 0m)
                throw new RowException(quantityColumn, "Opening stock must be greater than zero.");
            if (summary.QuantityOnHand > 0m || balances[item.Id].Any(balance => balance.QuantityOnHand > 0m) ||
                (await inventory.GetStockTransactionsAsync(item.Id, token)).Count > 0)
            {
                throw new RowException(quantityColumn,
                    "This item already has stock or stock history. Use the stock actions to change its quantity.");
            }
            if (!item.IsActive)
                throw new RowException(itemColumn, "The item is inactive.");
            if (!warehouse.IsActive)
                throw new RowException(warehouseColumn, "The warehouse is inactive.");
            if (!location.IsActive)
                throw new RowException(locationColumn, "The storage location is inactive.");
            if (!newStockItems.Add(item.Id))
                throw new RowException(itemColumn, "Only one opening stock row per item is allowed.");

            return new(quantityColumn, true, () =>
                inventory.CreateStockAsync(new(item.Id, location.Id, quantity, reorderLevel, remarks), token));
        };
    }
}
