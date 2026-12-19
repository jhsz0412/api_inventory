using Approvals.Application.DTOs.Workflows;
using Approvals.Domain.Enums;

namespace Approvals.Application.Interfaces;

public interface IApprovalWorkflowService
{
    Task<IReadOnlyList<ApprovalWorkflowDepartmentOption>> GetDepartmentOptionsAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ApprovalWorkflowApproverOption>> GetApproverOptionsAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a workflow and activates it immediately. Activating the new
    /// workflow deactivates the previous active workflow of the same
    /// department and approval type; workflows of other types are untouched.
    /// </summary>
    Task<ApprovalWorkflowResponse> CreateAsync(
        CreateApprovalWorkflowRequest request,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default);

    Task<ApprovalWorkflowResponse?> GetByIdAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Workflows of a department, optionally narrowed to one approval type.
    /// </summary>
    Task<IReadOnlyCollection<ApprovalWorkflowResponse>> GetByDepartmentAsync(
        Guid departmentId,
        ApprovalType? approvalType = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Trusted cross-module read used to check whether a department has an
    /// active workflow for an approval type before a record changes state. It
    /// does not apply the caller's departmental visibility, because the caller
    /// is a trusted internal integration, not a caller-facing read. Never
    /// expose it over HTTP.
    /// </summary>
    Task<IReadOnlyCollection<ApprovalWorkflowResponse>>
        GetByDepartmentForIntegrationAsync(
            Guid departmentId,
            ApprovalType approvalType = ApprovalType.Requisition,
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
