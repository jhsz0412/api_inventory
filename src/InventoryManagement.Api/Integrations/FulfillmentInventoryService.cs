using Fulfillment.Application.Contracts;
using Inventory.Application.Services;

namespace InventoryManagement.Api.Integrations;

public sealed class FulfillmentInventoryService(
    IInventoryService inventoryService)
    : IFulfillmentInventoryService
{
    public async Task<IReadOnlyCollection<FulfillmentWarehouseInfo>>
        GetWarehousesAsync(CancellationToken cancellationToken = default)
    {
        var warehouses = await inventoryService.GetWarehousesAsync(
            cancellationToken);

        return warehouses
            .Select(warehouse => new FulfillmentWarehouseInfo(
                warehouse.Id,
                warehouse.Code,
                warehouse.Name,
                warehouse.IsActive))
            .ToArray();
    }

    public async Task<FulfillmentWarehouseInfo?> GetWarehouseAsync(
        Guid warehouseId,
        CancellationToken cancellationToken = default)
    {
        var warehouse = await inventoryService.GetWarehouseByIdAsync(
            warehouseId,
            cancellationToken);

        return warehouse is null
            ? null
            : new FulfillmentWarehouseInfo(
                warehouse.Id,
                warehouse.Code,
                warehouse.Name,
                warehouse.IsActive);
    }

    public async Task<IReadOnlyCollection<FulfillmentStorageLocationInfo>>
        GetStorageLocationsAsync(
            Guid warehouseId,
            CancellationToken cancellationToken = default)
    {
        var warehouse = await inventoryService.GetWarehouseByIdAsync(
            warehouseId,
            cancellationToken);

        var locations = await inventoryService.GetStorageLocationsByWarehouseIdAsync(
            warehouseId,
            cancellationToken);

        return locations
            .Select(location => new FulfillmentStorageLocationInfo(
                location.Id,
                location.WarehouseId,
                warehouse?.Code ?? string.Empty,
                warehouse?.Name ?? string.Empty,
                location.Code,
                location.Name,
                location.IsActive))
            .ToArray();
    }

    public async Task<FulfillmentStorageLocationInfo?> GetStorageLocationAsync(
        Guid storageLocationId,
        CancellationToken cancellationToken = default)
    {
        var location = await inventoryService.GetStorageLocationByIdAsync(
            storageLocationId,
            cancellationToken);

        if (location is null)
            return null;

        var warehouse = await inventoryService.GetWarehouseByIdAsync(
            location.WarehouseId,
            cancellationToken);

        return new FulfillmentStorageLocationInfo(
            location.Id,
            location.WarehouseId,
            warehouse?.Code ?? string.Empty,
            warehouse?.Name ?? string.Empty,
            location.Code,
            location.Name,
            location.IsActive);
    }

    public async Task<IReadOnlyDictionary<Guid, FulfillmentInventoryItemInfo>>
        GetItemsAsync(
            IReadOnlyCollection<Guid> inventoryItemIds,
            CancellationToken cancellationToken = default)
    {
        if (inventoryItemIds.Count == 0)
            return new Dictionary<Guid, FulfillmentInventoryItemInfo>();

        var items = await inventoryService.GetItemsByIdsAsync(
            inventoryItemIds,
            cancellationToken);

        var units = await inventoryService.GetUnitsOfMeasureAsync(
            cancellationToken);

        var unitsById = units.ToDictionary(unit => unit.Id);

        return items.ToDictionary(
            item => item.Id,
            item => new FulfillmentInventoryItemInfo(
                item.Id,
                item.StockNumber,
                item.Name,
                unitsById.GetValueOrDefault(item.UnitOfMeasureId)?.Name
                    ?? string.Empty,
                item.IsActive));
    }

    public async Task<FulfillmentItemAvailability> GetAvailabilityAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        var item = await inventoryService.GetItemByIdAsync(
            inventoryItemId,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Inventory item '{inventoryItemId}' was not found.");

        var balances = await inventoryService.GetLocationStockBalancesByItemIdAsync(
            item.Id,
            cancellationToken);

        var locations = new List<FulfillmentLocationBalanceInfo>();

        foreach (var balance in balances)
        {
            var location = await inventoryService.GetStorageLocationByIdAsync(
                balance.StorageLocationId,
                cancellationToken);

            if (location is null)
                continue;

            locations.Add(new FulfillmentLocationBalanceInfo(
                location.WarehouseId,
                balance.StorageLocationId,
                balance.QuantityOnHand));
        }

        return new FulfillmentItemAvailability(
            item.Id,
            locations.Sum(location => location.QuantityOnHand),
            locations);
    }
}
