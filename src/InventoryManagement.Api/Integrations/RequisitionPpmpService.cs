using Planning.Application.Contracts;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Adapts the Planning PPMP application service to the contract used by the
/// Requisitions module. Requisitions never references Planning directly.
/// </summary>
public sealed class RequisitionPpmpService(
    IPpmpService ppmpService) : IRequisitionPpmpService
{
    public Task<bool?> IsFiscalYearOpenAsync(
        Guid fiscalYearId,
        CancellationToken cancellationToken = default)
    {
        return ppmpService.IsFiscalYearOpenAsync(
            fiscalYearId,
            cancellationToken);
    }

    public async Task<RequisitionPpmpItem?> GetPpmpItemAsync(
        Guid ppmpItemId,
        CancellationToken cancellationToken = default)
    {
        var item = await ppmpService.GetItemAvailabilityAsync(
            ppmpItemId,
            cancellationToken);

        return item is null
            ? null
            : new RequisitionPpmpItem(
                item.PpmpItemId,
                item.PpmpId,
                item.FiscalYearId,
                item.DepartmentId,
                item.PpmpStatus,
                item.FiscalYearIsOpen,
                item.InventoryItemId,
                item.EstimatedUnitCost,
                item.ApprovedQuantity,
                item.ReservedQuantity,
                item.FulfilledQuantity,
                item.ApprovedBudget,
                item.ReservedBudget,
                item.FulfilledBudget);
    }
}
