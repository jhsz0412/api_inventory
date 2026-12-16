namespace Planning.Application.DTOs.Ppmps;

public sealed record PpmpResponse(
    Guid Id,
    Guid FiscalYearId,
    Guid DepartmentId,
    Guid? CreatedByEmployeeId,
    string Code,
    string? Description,
    string Status,
    decimal TotalEstimatedBudget,
    DateTime? SubmittedAtUtc,
    DateTime? ApprovedAtUtc,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    IReadOnlyCollection<PpmpItemResponse> Items,
    IReadOnlyCollection<PpmpApprovalHistoryResponse> ApprovalHistory);

public sealed record PpmpItemResponse(
    Guid Id,
    Guid PpmpId,
    Guid InventoryItemId,
    string? ItemCode,
    string? ItemName,
    string? UnitOfMeasureCode,
    decimal PlannedQuantity,
    decimal EstimatedUnitCost,
    decimal EstimatedTotalCost,
    decimal? ApprovedQuantity,
    decimal? ApprovedUnitCost,
    decimal? ApprovedTotalCost,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record PpmpApprovalHistoryResponse(
    Guid Id,
    string Action,
    Guid? ActorEmployeeId,
    string? ActorEmployeeName,
    string? PreviousStatus,
    string? NewStatus,
    string? Comments,
    DateTime OccurredAtUtc);
