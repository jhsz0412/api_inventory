using Approvals.Domain.Enums;

namespace Approvals.Application.DTOs.Approvals;

public sealed class PpmpApprovalResponse
{
    public Guid Id { get; init; }

    public Guid PpmpId { get; init; }

    public Guid DepartmentId { get; init; }

    public bool IsCompleted { get; init; }

    public bool IsRejected { get; init; }

    /// <summary>
    /// True when the PPMP left the approval flow before a decision, for
    /// example because it was returned for revision.
    /// </summary>
    public bool IsCancelled { get; init; }

    public DateTime StartedAtUtc { get; init; }

    public DateTime? CompletedAtUtc { get; init; }

    public Guid? CurrentApproverEmployeeId { get; init; }

    /// <summary>
    /// Display name of the current approver. Null when nobody is waiting.
    /// </summary>
    public string? CurrentApproverEmployeeName { get; init; }

    public List<PpmpApprovalStepResponse> Steps { get; init; } = [];
}

public sealed class PpmpApprovalStepResponse
{
    public Guid Id { get; init; }

    public Guid ApproverEmployeeId { get; init; }

    /// <summary>
    /// Display name of the assigned approver, resolved through the
    /// Organization module. Null when the employee no longer exists.
    /// </summary>
    public string? ApproverEmployeeName { get; init; }

    public int SequenceOrder { get; init; }

    public ApprovalStepStatus Status { get; init; }

    public DateTime? ActedAtUtc { get; init; }

    public string? Comments { get; init; }
}
