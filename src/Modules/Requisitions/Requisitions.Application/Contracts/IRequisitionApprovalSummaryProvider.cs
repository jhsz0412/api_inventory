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

    /// <summary>
    /// True when the employee is assigned to any step of the approval process
    /// of that exact requisition. This is a narrow read-access lookup for an
    /// assigned approver; it never grants approval authority and never grants
    /// access to other requisitions.
    /// </summary>
    Task<bool> IsAssignedApproverAsync(
        Guid requisitionId,
        Guid employeeId,
        CancellationToken cancellationToken = default);
}

public sealed record RequisitionApprovalSummary(
    Guid RequisitionId,
    bool IsCompleted,
    bool IsRejected,
    Guid? CurrentApproverEmployeeId,
    Guid? ApprovedByEmployeeId,
    DateTime? ApprovedAtUtc);
