using Approvals.Domain.Enums;

namespace Approvals.Domain.Entities;

public sealed class PpmpApprovalStep
{
    public Guid Id { get; private set; }
    public Guid PpmpApprovalId { get; private set; }
    public Guid ApproverEmployeeId { get; private set; }
    public int SequenceOrder { get; private set; }
    public ApprovalStepStatus Status { get; private set; }
    public DateTime? ActedAtUtc { get; private set; }
    public string? Comments { get; private set; }

    /// <summary>
    /// Optimistic concurrency token. Prevents two simultaneous decisions on the
    /// same step from both being saved (for example, a double-clicked approve).
    /// </summary>
    public byte[] RowVersion { get; private set; } = [];

    private PpmpApprovalStep()
    {
    }

    internal PpmpApprovalStep(
        Guid approvalId,
        Guid approverEmployeeId,
        int sequenceOrder)
    {
        Id = Guid.NewGuid();
        PpmpApprovalId = approvalId;
        ApproverEmployeeId = approverEmployeeId;
        SequenceOrder = sequenceOrder;
        Status = ApprovalStepStatus.Pending;
    }

    internal void Approve(string? comments)
    {
        EnsurePending();

        Status = ApprovalStepStatus.Approved;
        ActedAtUtc = DateTime.UtcNow;
        Comments = NormalizeComments(comments);
    }

    internal void Reject(string? comments)
    {
        EnsurePending();

        Status = ApprovalStepStatus.Rejected;
        ActedAtUtc = DateTime.UtcNow;
        Comments = NormalizeComments(comments);
    }

    private void EnsurePending()
    {
        if (Status != ApprovalStepStatus.Pending)
            throw new InvalidOperationException(
                "Only pending approval steps can receive a decision.");
    }

    private static string? NormalizeComments(string? comments)
    {
        if (string.IsNullOrWhiteSpace(comments))
            return null;

        var normalized = comments.Trim();

        if (normalized.Length > 2000)
            throw new ArgumentException(
                "Comments cannot exceed 2000 characters.",
                nameof(comments));

        return normalized;
    }
}
