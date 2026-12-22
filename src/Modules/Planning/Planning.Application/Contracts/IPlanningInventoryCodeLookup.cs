namespace Planning.Application.Contracts;

public interface IPlanningInventoryCodeLookup
{
    Task<IReadOnlyDictionary<string, PlanningInventoryItemInfo>> GetByCodesAsync(
        IReadOnlyCollection<string> codes,
        CancellationToken cancellationToken = default);
}
