using System.ComponentModel.DataAnnotations;

namespace Requisitions.Application.DTOs;

public sealed class RequisitionHistoryRequest
{
    [StringLength(200)] public string? Search { get; init; }
    public Guid? CreatorId { get; init; }
    public string? Status { get; init; }
    public string? Action { get; init; }
    public DateOnly? FromDate { get; init; }
    public DateOnly? ToDate { get; init; }
    public Guid? FiscalYearId { get; init; }
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 100)] public int PageSize { get; init; } = 25;
}

public sealed record RequisitionHistorySummary(Guid Id, string RequisitionNumber, Guid CreatorId, string? Creator,
    Guid DepartmentId, string? Department, Guid FiscalYearId, string? FiscalYear, string Status, string Purpose);

public sealed record RequisitionHistoryEvent(string Id, Guid RequisitionId, string RequisitionNumber,
    string Action, string Source, DateTime OccurredAtUtc, Guid? ActorEmployeeId = null, string? Actor = null,
    string? PreviousStatus = null, string? NewStatus = null, string? Remarks = null,
    Guid? DeliveryId = null, string? DeliveryNumber = null, Guid? IssuanceId = null, string? IssuanceNumber = null,
    Guid? ExceptionId = null, string? ExceptionType = null, string? ExceptionStatus = null, string? RelatedReference = null);

public sealed record RequisitionHistoryResponse(IReadOnlyList<RequisitionHistoryEvent> Items,
    IReadOnlyList<RequisitionHistorySummary> Requisitions, int TotalCount, int Page, int PageSize,
    IReadOnlyList<RequisitionListOption> Creators, IReadOnlyList<RequisitionListOption> FiscalYears, IReadOnlyList<string> Actions);

public sealed record RequisitionHistoryDetailResponse(RequisitionHistorySummary Requisition, RequisitionHistoryResponse History);
