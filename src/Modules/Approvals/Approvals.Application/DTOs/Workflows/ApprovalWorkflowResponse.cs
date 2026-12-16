using Approvals.Domain.Enums;

namespace Approvals.Application.DTOs.Workflows;

public sealed class ApprovalWorkflowResponse
{
    public Guid Id { get; init; }

    public Guid DepartmentId { get; init; }

    /// <summary>
    /// The business process this workflow approves: Requisition or PPMP.
    /// </summary>
    public ApprovalType ApprovalType { get; init; }

    public string Name { get; init; } = string.Empty;

    public bool IsActive { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    public DateTime UpdatedAtUtc { get; init; }

    public List<ApprovalWorkflowStepResponse> Steps { get; init; } = [];
}

public sealed class ApprovalWorkflowStepResponse
{
    public Guid Id { get; init; }

    public Guid ApproverEmployeeId { get; init; }

    /// <summary>
    /// Display name of the assigned approver, resolved through the
    /// Organization module. Null when the employee no longer exists.
    /// </summary>
    public string? ApproverEmployeeName { get; init; }

    public int SequenceOrder { get; init; }
}