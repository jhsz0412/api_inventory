using Planning.Application.Contracts;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Adapts the Planning PPMP application service to the contract used by the
/// Requisitions module. Requisitions never references Planning directly.
/// </summary>
public sealed class RequisitionPpmpService(
    IPpmpService ppmpService,
    IFiscalYearService fiscalYearService) : IRequisitionPpmpService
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

    public async Task<IReadOnlyDictionary<Guid, RequisitionFiscalYearInfo>>
        GetFiscalYearsAsync(
            IReadOnlyCollection<Guid> fiscalYearIds,
            CancellationToken cancellationToken = default)
    {
        if (fiscalYearIds.Count == 0)
            return new Dictionary<Guid, RequisitionFiscalYearInfo>();

        var requestedIds = fiscalYearIds.ToHashSet();

        var fiscalYears = await fiscalYearService.GetAllAsync(
            cancellationToken);

        return fiscalYears
            .Where(fiscalYear => requestedIds.Contains(fiscalYear.Id))
            .ToDictionary(
                fiscalYear => fiscalYear.Id,
                fiscalYear => new RequisitionFiscalYearInfo(
                    fiscalYear.Id,
                    fiscalYear.Code,
                    fiscalYear.Name,
                    fiscalYear.Status));
    }
}
