using Approvals.Domain.Enums;

namespace Approvals.Application.DTOs.Approvals;

/// <summary>
/// Repository projection for one pending step assigned to an approver.
/// Requisition-specific fields are filled by the application service through
/// the Requisitions module contract.
/// </summary>
public sealed record PendingApprovalStepData(
    Guid ApprovalId,
    Guid RequisitionId,
    Guid DepartmentId,
    Guid StepId,
    Guid ApproverEmployeeId,
    int SequenceOrder,
    int TotalSteps,
    bool IsCompleted,
    bool IsRejected,
    DateTime StartedAtUtc);

public sealed record PendingApprovalStepPage(
    IReadOnlyCollection<PendingApprovalStepData> Items,
    int TotalCount);

public sealed class PendingApprovalPageResponse
{
    public int Page { get; init; }

    public int PageSize { get; init; }

    public int TotalCount { get; init; }

    public IReadOnlyCollection<PendingApprovalResponse> Items { get; init; } = [];
}

public sealed class PendingApprovalResponse
{
    public Guid ApprovalId { get; init; }

    public Guid StepId { get; init; }

    public Guid RequisitionId { get; init; }

    public string RequisitionNumber { get; init; } = string.Empty;

    public Guid DepartmentId { get; init; }

    public string? DepartmentName { get; init; }

    public Guid RequestedByEmployeeId { get; init; }

    /// <summary>
    /// Display name of the employee who requested the requisition. Null when
    /// the employee record can no longer be resolved.
    /// </summary>
    public string? RequestedByEmployeeName { get; init; }

    public DateTime RequisitionRequestedAtUtc { get; init; }

    public DateTime ApprovalStartedAtUtc { get; init; }

    public int CurrentSequenceOrder { get; init; }

    public int TotalSteps { get; init; }

    public string ApprovalStatus { get; init; } = string.Empty;

    public string RequisitionStatus { get; init; } = string.Empty;

    public ApprovalStepStatus StepStatus { get; init; }
}
