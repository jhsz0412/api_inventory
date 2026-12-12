using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.Api.Integrations;

public sealed class RequisitionInventoryService : IRequisitionInventoryService
{
    private readonly IInventoryService _inventoryService;

    public RequisitionInventoryService(IInventoryService inventoryService)
    {
        _inventoryService = inventoryService;
    }

    public async Task<RequisitionInventoryItem?> GetItemAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        var item = await _inventoryService.GetItemByIdAsync(
            inventoryItemId,
            cancellationToken);

        if (item is null)
            return null;

        var unit = await _inventoryService.GetUnitOfMeasureByIdAsync(
            item.UnitOfMeasureId,
            cancellationToken);

        return Map(item, unit);
    }

    public async Task<IReadOnlyDictionary<Guid, RequisitionInventoryItem>>
        GetItemsAsync(
            IReadOnlyCollection<Guid> inventoryItemIds,
            CancellationToken cancellationToken = default)
    {
        if (inventoryItemIds.Count == 0)
            return new Dictionary<Guid, RequisitionInventoryItem>();

        var items = await _inventoryService.GetItemsByIdsAsync(
            inventoryItemIds,
            cancellationToken);

        var units = await _inventoryService.GetUnitsOfMeasureAsync(
            cancellationToken);

        var unitsById = units.ToDictionary(unit => unit.Id);

        return items.ToDictionary(
            item => item.Id,
            item => Map(
                item,
                unitsById.GetValueOrDefault(item.UnitOfMeasureId)));
    }

    public async Task<decimal?> GetAvailableQuantityAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        var item = await _inventoryService.GetItemByIdAsync(
            inventoryItemId,
            cancellationToken);

        if (item is null)
            return null;

        var balance = await _inventoryService.GetStockBalanceAsync(
            inventoryItemId,
            cancellationToken);

        return balance?.QuantityOnHand ?? 0m;
    }

    private static RequisitionInventoryItem Map(
        InventoryItem item,
        UnitOfMeasure? unit)
    {
        return new RequisitionInventoryItem(
            item.ItemCode,
            item.StockNumber,
            item.Name,
            unit?.Code ?? string.Empty,
            unit?.Name ?? string.Empty,
            item.IsActive);
    }
}
