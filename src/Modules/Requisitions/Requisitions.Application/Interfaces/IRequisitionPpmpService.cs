namespace Requisitions.Application.Interfaces;

/// <summary>
/// Planning snapshot required by the Requisitions module. Keeping this
/// contract in Requisitions avoids a direct project reference to Planning.
/// </summary>
public sealed record RequisitionPpmpItem(
    Guid PPMPItemId,
    Guid PPMPId,
    Guid FiscalYearId,
    Guid DepartmentId,
    string PPMPStatus,
    bool FiscalYearIsOpen,
    Guid InventoryItemId,
    decimal EstimatedUnitCost,
    decimal ApprovedQuantity,
    decimal ReservedQuantity,
    decimal FulfilledQuantity,
    decimal ApprovedBudget,
    decimal ReservedBudget,
    decimal FulfilledBudget);

public interface IRequisitionPpmpService
{
    Task<bool?> IsFiscalYearOpenAsync(
        Guid fiscalYearId,
        CancellationToken cancellationToken = default);

    Task<RequisitionPpmpItem?> GetPpmpItemAsync(
        Guid ppmpItemId,
        CancellationToken cancellationToken = default);
}
