using Approvals.Application.DTOs.Approvals;

namespace Approvals.Application.Interfaces;

public interface IRequisitionApprovalService
{
    Task<RequisitionApprovalResponse> StartAsync(
        Guid requisitionId,
        Guid departmentId,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Caller-facing read. Returns <see langword="null"/> when the caller
    /// cannot see the approval: no access context, another department without
    /// global read, and no step assignment on this approval.
    /// </summary>
    Task<RequisitionApprovalResponse?> GetByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Trusted cross-module read for the approval coordinator. It does not
    /// apply departmental visibility because the coordinator applies the
    /// approval workflow authorization rules. Never expose it over HTTP.
    /// </summary>
    Task<RequisitionApprovalResponse?> GetByRequisitionIdForIntegrationAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Trusted cross-module read used to enrich requisition responses. The
    /// requisition side already applies departmental visibility. Never expose
    /// it over HTTP.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, RequisitionApprovalResponse>>
        GetByRequisitionIdsAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default);

    /// <summary>
    /// Trusted cross-module lookup used by the requisition read path to let an
    /// assigned approver open the specific requisition. It does not apply
    /// departmental visibility and it never grants approval authority. Never
    /// expose it over HTTP.
    /// </summary>
    Task<bool> IsAssignedApproverAsync(
        Guid requisitionId,
        Guid employeeId,
        CancellationToken cancellationToken = default);

    Task<RequisitionApprovalResponse> ApproveAsync(
        Guid requisitionId,
        Guid actorEmployeeId,
        ApprovalActionRequest request,
        CancellationToken cancellationToken = default);

    Task<RequisitionApprovalResponse> ReturnAsync(
        Guid requisitionId, Guid actorEmployeeId, ApprovalActionRequest request,
        CancellationToken cancellationToken = default);

    Task<RequisitionApprovalResponse> CancelAsync(
        Guid requisitionId, Guid actorEmployeeId,
        CancellationToken cancellationToken = default);

    Task<RequisitionApprovalResponse> RejectAsync(
        Guid requisitionId,
        Guid actorEmployeeId,
        ApprovalActionRequest request,
        CancellationToken cancellationToken = default);
}