namespace Planning.Application.Contracts;

public sealed record PlanningInventoryItemInfo(
    Guid Id,
    string ItemCode,
    string Name,
    bool IsActive,
    Guid UnitOfMeasureId,
    string UnitOfMeasureCode,
    string UnitOfMeasureName,
    bool UnitOfMeasureIsActive);

/// <summary>
/// Planning-side contract for reading Inventory master data without
/// duplicating it or referencing the Inventory module directly.
/// </summary>
public interface IPlanningInventoryLookup
{
    Task<PlanningInventoryItemInfo?> GetByIdAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, PlanningInventoryItemInfo>> GetByIdsAsync(
        IReadOnlyCollection<Guid> inventoryItemIds,
        CancellationToken cancellationToken = default);
}
