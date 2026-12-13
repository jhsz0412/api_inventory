using Approvals.Application.DTOs.Workflows;

namespace Approvals.Application.Interfaces;

public interface IApprovalWorkflowService
{
    Task<ApprovalWorkflowResponse> CreateAsync(
        CreateApprovalWorkflowRequest request,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default);

    Task<ApprovalWorkflowResponse?> GetByIdAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<ApprovalWorkflowResponse>> GetByDepartmentAsync(
        Guid departmentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Trusted cross-module read used to check whether a department has an
    /// active approval workflow before a requisition changes state. It does
    /// not apply the caller's departmental visibility, because the caller is a
    /// trusted internal integration, not a caller-facing read. Never expose it
    /// over HTTP.
    /// </summary>
    Task<IReadOnlyCollection<ApprovalWorkflowResponse>>
        GetByDepartmentForIntegrationAsync(
            Guid departmentId,
            CancellationToken cancellationToken = default);

    Task<ApprovalWorkflowResponse> UpdateAsync(
        Guid workflowId,
        UpdateApprovalWorkflowRequest request,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default);

    Task<ApprovalWorkflowResponse> SetStatusAsync(
        Guid workflowId,
        SetApprovalWorkflowStatusRequest request,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default);
}
