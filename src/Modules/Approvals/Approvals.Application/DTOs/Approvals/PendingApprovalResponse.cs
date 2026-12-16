using Approvals.Domain.Enums;

namespace Approvals.Application.DTOs.Approvals;

/// <summary>
/// Repository projection for one pending step assigned to an approver. The
/// document-specific fields (number, requester, status) are filled by the
/// application service through the module contracts, so the inbox can combine
/// requisition and PPMP work without joining across modules in the database.
/// </summary>
public sealed record PendingApprovalItemData(
    ApprovalType ApprovalType,
    Guid ApprovalId,
    Guid SubjectId,
    Guid DepartmentId,
    Guid StepId,
    Guid ApproverEmployeeId,
    int SequenceOrder,
    int TotalSteps,
    bool IsCompleted,
    bool IsRejected,
    bool IsCancelled,
    DateTime StartedAtUtc);

public sealed record PendingApprovalItemPage(
    IReadOnlyCollection<PendingApprovalItemData> Items,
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
    /// <summary>
    /// Discriminator for the document awaiting the decision:
    /// <see cref="ApprovalType.Requisition"/> or <see cref="ApprovalType.Ppmp"/>.
    /// </summary>
    public ApprovalType ApprovalType { get; init; }

    public Guid ApprovalId { get; init; }

    public Guid StepId { get; init; }

    /// <summary>
    /// Requisition id or PPMP id, depending on <see cref="ApprovalType"/>.
    /// </summary>
    public Guid SubjectId { get; init; }

    /// <summary>
    /// Requisition number or PPMP code, depending on <see cref="ApprovalType"/>.
    /// </summary>
    public string SubjectNumber { get; init; } = string.Empty;

    public Guid DepartmentId { get; init; }

    public string? DepartmentName { get; init; }

    public Guid RequestedByEmployeeId { get; init; }

    /// <summary>
    /// Display name of the employee who requested the document. Null when the
    /// employee record can no longer be resolved.
    /// </summary>
    public string? RequestedByEmployeeName { get; init; }

    /// <summary>
    /// When the document was requested, or when the PPMP was submitted.
    /// </summary>
    public DateTime RequestedAtUtc { get; init; }

    public DateTime ApprovalStartedAtUtc { get; init; }

    public int CurrentSequenceOrder { get; init; }

    public int TotalSteps { get; init; }

    public string ApprovalStatus { get; init; } = string.Empty;

    /// <summary>
    /// Current requisition or PPMP status, for example "Submitted".
    /// </summary>
    public string SubjectStatus { get; init; } = string.Empty;

    public ApprovalStepStatus StepStatus { get; init; }
}
