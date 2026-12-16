using Approvals.Application.DTOs.Approvals;

namespace Approvals.Application.Interfaces;

public interface IPpmpApprovalService
{
    Task<PpmpApprovalResponse> StartAsync(
        Guid ppmpId,
        Guid departmentId,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Caller-facing read. Returns <see langword="null"/> when the caller
    /// cannot see the approval: no access context, another department without
    /// global read, and no step assignment on this approval.
    /// </summary>
    Task<PpmpApprovalResponse?> GetByPpmpIdAsync(
        Guid ppmpId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Trusted cross-module read for the PPMP approval coordinator. It does not
    /// apply departmental visibility because the coordinator applies the
    /// approval workflow authorization rules. Never expose it over HTTP.
    /// </summary>
    Task<PpmpApprovalResponse?> GetByPpmpIdForIntegrationAsync(
        Guid ppmpId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Trusted cross-module lookup used by the PPMP read path to let an
    /// assigned approver open the specific PPMP. It does not apply departmental
    /// visibility and it never grants approval authority. Never expose it over
    /// HTTP.
    /// </summary>
    Task<bool> IsAssignedApproverAsync(
        Guid ppmpId,
        Guid employeeId,
        CancellationToken cancellationToken = default);

    Task<PpmpApprovalResponse> ApproveAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        ApprovalActionRequest request,
        CancellationToken cancellationToken = default);

    Task<PpmpApprovalResponse> RejectAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        ApprovalActionRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes the open approval process without a decision, used when the PPMP
    /// leaves the approval flow. Returns <see langword="null"/> when no process
    /// exists; an already closed process is returned unchanged, so a retry is
    /// safe.
    /// </summary>
    Task<PpmpApprovalResponse?> CancelActiveAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        string? comments = null,
        CancellationToken cancellationToken = default);
}
