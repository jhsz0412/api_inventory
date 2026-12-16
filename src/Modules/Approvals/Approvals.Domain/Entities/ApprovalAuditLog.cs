using Approvals.Domain.Enums;

namespace Approvals.Domain.Entities;

/// <summary>
/// Append-only audit record. This entity deliberately exposes no update or
/// delete operations; audit history must remain immutable.
/// </summary>
public sealed class ApprovalAuditLog
{
    public Guid Id { get; private set; }

    /// <summary>
    /// The business process this entry belongs to. Requisition entries fill
    /// <see cref="RequisitionApprovalId"/>/<see cref="RequisitionId"/>; PPMP
    /// entries fill <see cref="PpmpApprovalId"/>/<see cref="PpmpId"/>.
    /// </summary>
    public ApprovalType ApprovalType { get; private set; }

    public Guid? RequisitionApprovalId { get; private set; }
    public Guid? RequisitionId { get; private set; }
    public Guid? PpmpApprovalId { get; private set; }
    public Guid? PpmpId { get; private set; }
    public Guid? DepartmentId { get; private set; }
    public Guid? DepartmentApprovalWorkflowId { get; private set; }
    public Guid ActorEmployeeId { get; private set; }
    public ApprovalAuditAction Action { get; private set; }
    public int? SequenceOrder { get; private set; }
    public string? PreviousStatus { get; private set; }
    public string? NewStatus { get; private set; }
    public string? Comments { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }

    private ApprovalAuditLog()
    {
    }

    public ApprovalAuditLog(
        Guid actorEmployeeId,
        ApprovalAuditAction action,
        Guid? requisitionApprovalId = null,
        Guid? requisitionId = null,
        Guid? departmentId = null,
        int? sequenceOrder = null,
        string? previousStatus = null,
        string? newStatus = null,
        string? comments = null,
        Guid? departmentApprovalWorkflowId = null,
        ApprovalType approvalType = ApprovalType.Requisition,
        Guid? ppmpApprovalId = null,
        Guid? ppmpId = null)
    {
        if (actorEmployeeId == Guid.Empty)
            throw new ArgumentException(
                "Actor employee ID is required.",
                nameof(actorEmployeeId));

        if (!Enum.IsDefined(approvalType))
            throw new ArgumentOutOfRangeException(
                nameof(approvalType),
                approvalType,
                "Unknown approval type.");

        if (requisitionApprovalId == Guid.Empty)
            throw new ArgumentException(
                "Approval ID cannot be empty.",
                nameof(requisitionApprovalId));

        if (requisitionId == Guid.Empty)
            throw new ArgumentException(
                "Requisition ID cannot be empty.",
                nameof(requisitionId));

        if (ppmpApprovalId == Guid.Empty)
            throw new ArgumentException(
                "PPMP approval ID cannot be empty.",
                nameof(ppmpApprovalId));

        if (ppmpId == Guid.Empty)
            throw new ArgumentException(
                "PPMP ID cannot be empty.",
                nameof(ppmpId));

        if (departmentId == Guid.Empty)
            throw new ArgumentException(
                "Department ID cannot be empty.",
                nameof(departmentId));

        if (sequenceOrder is < 1)
            throw new ArgumentOutOfRangeException(
                nameof(sequenceOrder));

        if (departmentApprovalWorkflowId == Guid.Empty)
            throw new ArgumentException(
                "Workflow ID cannot be empty.",
                nameof(departmentApprovalWorkflowId));

        Id = Guid.NewGuid();
        ActorEmployeeId = actorEmployeeId;
        Action = action;
        ApprovalType = approvalType;
        RequisitionApprovalId = requisitionApprovalId;
        RequisitionId = requisitionId;
        PpmpApprovalId = ppmpApprovalId;
        PpmpId = ppmpId;
        DepartmentId = departmentId;
        DepartmentApprovalWorkflowId = departmentApprovalWorkflowId;
        SequenceOrder = sequenceOrder;
        PreviousStatus = Normalize(previousStatus, 100);
        NewStatus = Normalize(newStatus, 100);
        Comments = Normalize(comments, 2000);
        OccurredAtUtc = DateTime.UtcNow;
    }

    private static string? Normalize(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var normalized = value.Trim();

        if (normalized.Length > maxLength)
            throw new ArgumentException(
                $"Value cannot exceed {maxLength} characters.");

        return normalized;
    }
}
