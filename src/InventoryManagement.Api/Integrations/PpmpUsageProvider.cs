using Planning.Application.Contracts;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Provides PPMP utilization to Planning using the Requisitions module as the
/// single source of truth for reserved and fulfilled quantities and budgets.
/// </summary>
public sealed class PpmpUsageProvider(
    IRequisitionRepository requisitionRepository) : IPpmpUsageProvider
{
    public async Task<IReadOnlyDictionary<Guid, PpmpItemUsageInfo>> GetUsageAsync(
        IReadOnlyCollection<Guid> ppmpItemIds,
        CancellationToken cancellationToken = default)
    {
        var usage = await requisitionRepository.GetPpmpItemUsageAsync(
            ppmpItemIds,
            cancellationToken);

        return usage.ToDictionary(
            entry => entry.PPMPItemId,
            entry => new PpmpItemUsageInfo(
                entry.PPMPItemId,
                entry.ReservedQuantity,
                entry.FulfilledQuantity,
                entry.ReservedBudget,
                entry.FulfilledBudget));
    }
}
