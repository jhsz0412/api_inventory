namespace Requisitions.Application.DTOs;

public sealed record RequisitionOverviewResponse(
    string AccessScope,
    int Total,
    IReadOnlyDictionary<string, int> Counts,
    IReadOnlyList<RequisitionOverviewRecentResponse> RecentRequisitions);

public sealed record RequisitionOverviewRecentResponse(
    Guid Id, string RequisitionNumber, Guid DepartmentId,
    DateTime RequestedAtUtc, string Status, Guid? FulfillmentId);
