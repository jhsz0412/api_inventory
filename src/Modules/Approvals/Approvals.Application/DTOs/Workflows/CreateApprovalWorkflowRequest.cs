using Approvals.Domain.Enums;

namespace Approvals.Application.DTOs.Workflows;

public sealed class CreateApprovalWorkflowRequest
{
    public Guid DepartmentId { get; init; }

    /// <summary>
    /// The business process the workflow approves. Defaults to requisition so
    /// existing clients keep working.
    /// </summary>
    public ApprovalType ApprovalType { get; init; } = ApprovalType.Requisition;

    public string Name { get; init; } = string.Empty;

    public List<ApprovalWorkflowStepRequest> Steps { get; init; } = [];
}

public sealed class ApprovalWorkflowStepRequest
{
    public Guid ApproverEmployeeId { get; init; }

    public int SequenceOrder { get; init; }
}
