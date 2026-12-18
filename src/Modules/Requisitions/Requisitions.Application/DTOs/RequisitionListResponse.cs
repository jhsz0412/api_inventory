namespace Requisitions.Application.DTOs;

public sealed record RequisitionListResponse(
    IReadOnlyList<RequisitionListItemResponse> Items, int TotalCount, int Page, int PageSize,
    IReadOnlyList<RequisitionListOption> Creators, IReadOnlyList<RequisitionListOption> FiscalYears);

public sealed record RequisitionListOption(Guid Id, string Label);

public sealed record RequisitionListItemResponse(
    Guid Id, string RequisitionNumber, string Purpose, string Status,
    Guid DepartmentId, string? DepartmentName, Guid RequestedByEmployeeId,
    string? CreatorName, string? RecipientName, Guid FiscalYearId, string? FiscalYearCode,
    DateTime RequestedAtUtc, string ApprovalStatus, int ItemCount,
    string? FulfillmentStatus, decimal RequestedQuantity, decimal IssuedQuantity, decimal ReceivedQuantity);
