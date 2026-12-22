using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Planning.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Supplies Inventory master data to Planning through the Inventory
/// application service. Planning stores only inventory item identifiers and
/// reads item and unit-of-measure details through this contract.
/// </summary>
public sealed class PlanningInventoryLookup(
    IInventoryService inventoryService) : IPlanningInventoryLookup, IPlanningInventoryCodeLookup
{
    public async Task<PlanningInventoryItemInfo?> GetByIdAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        var item = await inventoryService.GetItemByIdAsync(
            inventoryItemId,
            cancellationToken);

        if (item is null)
            return null;

        var units = await inventoryService.GetUnitsOfMeasureAsync(
            cancellationToken);

        var unit = units.FirstOrDefault(
            candidate => candidate.Id == item.UnitOfMeasureId);

        return Map(item, unit);
    }

    public async Task<IReadOnlyDictionary<Guid, PlanningInventoryItemInfo>>
        GetByIdsAsync(
            IReadOnlyCollection<Guid> inventoryItemIds,
            CancellationToken cancellationToken = default)
    {
        if (inventoryItemIds.Count == 0)
            return new Dictionary<Guid, PlanningInventoryItemInfo>();

        var requestedIds = inventoryItemIds
            .Where(id => id != Guid.Empty)
            .ToHashSet();

        if (requestedIds.Count == 0)
            return new Dictionary<Guid, PlanningInventoryItemInfo>();

        var items = await inventoryService.GetItemsAsync(cancellationToken);
        var units = await inventoryService.GetUnitsOfMeasureAsync(
            cancellationToken);

        var unitsById = units.ToDictionary(unit => unit.Id);

        return items
            .Where(item => requestedIds.Contains(item.Id))
            .ToDictionary(
                item => item.Id,
                item => Map(
                    item,
                    unitsById.GetValueOrDefault(item.UnitOfMeasureId)));
    }

    public async Task<IReadOnlyDictionary<string, PlanningInventoryItemInfo>> GetByCodesAsync(
        IReadOnlyCollection<string> codes,
        CancellationToken cancellationToken = default)
    {
        var requested = codes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (requested.Count == 0)
            return new Dictionary<string, PlanningInventoryItemInfo>(StringComparer.OrdinalIgnoreCase);

        var items = await inventoryService.GetItemsAsync(cancellationToken);
        var units = await inventoryService.GetUnitsOfMeasureAsync(cancellationToken);
        var unitsById = units.ToDictionary(unit => unit.Id);
        return items.Where(item => requested.Contains(item.ItemCode))
            .ToDictionary(item => item.ItemCode,
                item => Map(item, unitsById.GetValueOrDefault(item.UnitOfMeasureId)),
                StringComparer.OrdinalIgnoreCase);
    }

    private static PlanningInventoryItemInfo Map(
        InventoryItem item,
        UnitOfMeasure? unit)
    {
        return new PlanningInventoryItemInfo(
            item.Id,
            item.ItemCode,
            item.Name,
            item.IsActive,
            item.UnitOfMeasureId,
            unit?.Code ?? string.Empty,
            unit?.Name ?? string.Empty,
            unit?.IsActive ?? false);
    }
}
