namespace Planning.Application.Contracts;

public sealed record PpmpItemUsageInfo(
    Guid PpmpItemId,
    decimal ReservedQuantity,
    decimal FulfilledQuantity,
    decimal ReservedBudget,
    decimal FulfilledBudget);

/// <summary>
/// Supplies authoritative requisition utilization to Planning. The API host
/// implements this contract using the Requisitions module.
/// </summary>
public interface IPpmpUsageProvider
{
    Task<IReadOnlyDictionary<Guid, PpmpItemUsageInfo>> GetUsageAsync(
        IReadOnlyCollection<Guid> ppmpItemIds,
        CancellationToken cancellationToken = default);
}
