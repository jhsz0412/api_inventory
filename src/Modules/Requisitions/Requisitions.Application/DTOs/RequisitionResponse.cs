namespace Requisitions.Application.DTOs;

public sealed record RequisitionResponse(
    Guid Id,
    string RequisitionNumber,
    Guid RequestedByEmployeeId,
    Guid DepartmentId,
    Guid FiscalYearId,
    DateTime RequestedAtUtc,
    string Purpose,
    string Status,
    IReadOnlyCollection<RequisitionItemResponse> Items,
    Guid? ReceivedByEmployeeId = null,
    RequisitionPartyResponse? RequestedBy = null,
    RequisitionPartyResponse? ReceivedBy = null,
    RequisitionDepartmentResponse? Department = null,
    RequisitionFiscalYearResponse? FiscalYear = null,
    string? ResponsibilityCenterCode = null,
    RequisitionApprovalInfoResponse? Approval = null,
    RequisitionPartyResponse? IssuedBy = null);

public sealed record RequisitionItemResponse(
    Guid Id,
    Guid PPMPItemId,
    Guid InventoryItemId,
    decimal QuantityRequested,
    decimal FulfilledQuantity,
    decimal EstimatedUnitCost,
    string? Notes,
    string? StockNumber = null,
    string? ItemName = null,
    string? UnitOfMeasure = null,
    string? UnitOfMeasureCode = null,
    decimal? RemainingQuantity = null);

public sealed record RequisitionPartyResponse(
    Guid EmployeeId,
    string EmployeeNumber,
    string FullName);

public sealed record RequisitionDepartmentResponse(
    Guid DepartmentId,
    string Code,
    string Name);

public sealed record RequisitionFiscalYearResponse(
    Guid FiscalYearId,
    string Code,
    string Name,
    string Status);

public sealed record RequisitionApprovalInfoResponse(
    Guid? ApprovedByEmployeeId,
    DateTime? ApprovedAtUtc,
    Guid? CurrentApproverEmployeeId,
    bool IsCompleted,
    bool IsRejected,
    RequisitionPartyResponse? ApprovedBy);
