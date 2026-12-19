using System.ComponentModel.DataAnnotations;

namespace Requisitions.Application.DTOs;

public sealed class RequisitionTrackingRequest
{
    [StringLength(200)]
    public string? Search { get; init; }
    public string? Status { get; init; }
    public string? Progress { get; init; }
    public string SortBy { get; init; } = "latestActivity";
    public bool Descending { get; init; } = true;
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;
    [Range(1, 100)]
    public int PageSize { get; init; } = 25;
}

public sealed record RequisitionTrackingResponse(
    IReadOnlyList<RequisitionTrackingItem> Items, int TotalCount, int Page, int PageSize);

public sealed record RequisitionTrackingItem(
    Guid Id, string RequisitionNumber, Guid CreatorId, string? Creator,
    Guid DepartmentId, string? Department, string Status, string ApprovalStatus,
    int? CurrentApprovalStep, DateTime? SubmittedAtUtc, DateTime? FinalApprovedAtUtc,
    string? FulfillmentStatus, decimal ApprovedQuantity, decimal IssuedQuantity,
    decimal DispatchedQuantity, decimal ReceivedQuantity, decimal OutstandingQuantity,
    string DeliveryStatus, string ReceivingStatus, bool HasOpenException,
    DateTime LastActivityAtUtc, string LifecycleStage);

public sealed record RequisitionTrackingDetailResponse(
    RequisitionTrackingItem Requisition, IReadOnlyList<RequisitionTrackingEvent> Timeline);

public sealed record RequisitionTrackingEvent(
    string Id, string EventType, DateTime OccurredAtUtc, string Source, string? ReferenceNumber = null);
