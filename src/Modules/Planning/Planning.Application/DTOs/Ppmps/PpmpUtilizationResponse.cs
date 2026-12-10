namespace Planning.Application.DTOs.Ppmps;

public sealed record PpmpUtilizationResponse(
    Guid PpmpId,
    Guid FiscalYearId,
    Guid DepartmentId,
    string Code,
    string Status,
    decimal ApprovedBudget,
    decimal ReservedBudget,
    decimal FulfilledBudget,
    decimal RemainingBudget,
    IReadOnlyCollection<PpmpItemUtilizationResponse> Items);

public sealed record PpmpItemUtilizationResponse(
    Guid PpmpItemId,
    Guid InventoryItemId,
    string? ItemCode,
    string? ItemName,
    string? UnitOfMeasureCode,
    decimal ApprovedQuantity,
    decimal ReservedQuantity,
    decimal FulfilledQuantity,
    decimal RemainingQuantity,
    decimal EstimatedUnitCost,
    decimal ApprovedBudget,
    decimal ReservedBudget,
    decimal FulfilledBudget,
    decimal RemainingBudget);
