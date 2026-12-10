namespace Planning.Application.DTOs.Ppmps;

/// <summary>
/// Snapshot used by the Requisitions module to enforce strict PPMP rules.
/// Quantities and budgets are the approved baseline; the caller derives the
/// remaining allocation from the current reserved and fulfilled values.
/// </summary>
public sealed record PpmpItemAvailabilityResponse(
    Guid PpmpItemId,
    Guid PpmpId,
    Guid FiscalYearId,
    Guid DepartmentId,
    string PpmpStatus,
    bool FiscalYearIsOpen,
    Guid InventoryItemId,
    decimal EstimatedUnitCost,
    decimal ApprovedQuantity,
    decimal ReservedQuantity,
    decimal FulfilledQuantity,
    decimal ApprovedBudget,
    decimal ReservedBudget,
    decimal FulfilledBudget);
