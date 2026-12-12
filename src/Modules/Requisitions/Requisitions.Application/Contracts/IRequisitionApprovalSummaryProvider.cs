namespace Requisitions.Application.Contracts;

/// <summary>
/// Read-only approval information needed to print the signatories on the RIS.
/// Implemented in the API host so the Requisitions module does not depend on
/// the Approvals module directly.
/// </summary>
public interface IRequisitionApprovalSummaryProvider
{
    Task<IReadOnlyDictionary<Guid, RequisitionApprovalSummary>> GetSummariesAsync(
        IReadOnlyCollection<Guid> requisitionIds,
        CancellationToken cancellationToken = default);
}

public sealed record RequisitionApprovalSummary(
    Guid RequisitionId,
    bool IsCompleted,
    bool IsRejected,
    Guid? CurrentApproverEmployeeId,
    Guid? ApprovedByEmployeeId,
    DateTime? ApprovedAtUtc);
