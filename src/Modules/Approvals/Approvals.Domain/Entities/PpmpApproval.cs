using Approvals.Domain.Enums;
using Approvals.Domain.Exceptions;

namespace Approvals.Domain.Entities;

/// <summary>
/// Snapshot of the PPMP approval chain at the moment the PPMP was submitted.
///
/// Later edits to the department's PPMP workflow never change this record, so a
/// submitted PPMP always keeps the approvers, order, and step count that were
/// in effect when it entered approval.
/// </summary>
public sealed class PpmpApproval
{
    public Guid Id { get; private set; }
    public Guid PpmpId { get; private set; }
    public Guid DepartmentId { get; private set; }
    public bool IsCompleted { get; private set; }
    public bool IsRejected { get; private set; }

    /// <summary>
    /// True when the PPMP was returned for revision while the chain was still
    /// pending. The process is closed without a decision so a resubmitted PPMP
    /// can start a fresh chain with the current workflow snapshot.
    /// </summary>
    public bool IsCancelled { get; private set; }

    public DateTime StartedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }

    /// <summary>
    /// True while the approval still has a pending step that can be decided.
    /// </summary>
    public bool IsActive => !IsCompleted && !IsRejected && !IsCancelled;

    private readonly List<PpmpApprovalStep> _steps = [];

    public IReadOnlyCollection<PpmpApprovalStep> Steps =>
        _steps.AsReadOnly();

    private PpmpApproval()
    {
    }

    public PpmpApproval(
        Guid ppmpId,
        Guid departmentId,
        IEnumerable<(Guid ApproverEmployeeId, int SequenceOrder)> approvers)
    {
        if (ppmpId == Guid.Empty)
            throw new ArgumentException(
                "PPMP ID is required.",
                nameof(ppmpId));

        if (departmentId == Guid.Empty)
            throw new ArgumentException(
                "Department ID is required.",
                nameof(departmentId));

        ArgumentNullException.ThrowIfNull(approvers);

        var assignedApprovers = approvers
            .OrderBy(x => x.SequenceOrder)
            .ToList();

        if (assignedApprovers.Count == 0)
            throw new ArgumentException(
                "At least one approver is required.",
                nameof(approvers));

        if (assignedApprovers.Any(x =>
                x.ApproverEmployeeId == Guid.Empty))
            throw new ArgumentException(
                "Approver employee IDs are required.",
                nameof(approvers));

        if (assignedApprovers.Select(x => x.ApproverEmployeeId)
            .Distinct().Count() != assignedApprovers.Count)
            throw new ArgumentException(
                "An employee cannot appear more than once in an approval sequence.",
                nameof(approvers));

        for (var i = 0; i < assignedApprovers.Count; i++)
        {
            if (assignedApprovers[i].SequenceOrder != i + 1)
                throw new ArgumentException(
                    "Approval steps must be consecutive, starting at 1.",
                    nameof(approvers));
        }

        Id = Guid.NewGuid();
        PpmpId = ppmpId;
        DepartmentId = departmentId;
        StartedAtUtc = DateTime.UtcNow;

        foreach (var approver in assignedApprovers)
        {
            _steps.Add(new PpmpApprovalStep(
                Id,
                approver.ApproverEmployeeId,
                approver.SequenceOrder));
        }
    }

    public PpmpApprovalStep GetCurrentStep()
    {
        if (IsCompleted || IsRejected || IsCancelled)
            throw new InvalidOperationException(
                "This approval process is no longer active.");

        return _steps
            .OrderBy(x => x.SequenceOrder)
            .First(x => x.Status == ApprovalStepStatus.Pending);
    }

    public void ApproveCurrentStep(
        Guid employeeId,
        string? comments = null)
    {
        var step = GetCurrentStep();

        if (step.ApproverEmployeeId != employeeId)
            throw new ApprovalAuthorizationException(
                "Only the currently assigned approver can approve this step.");

        step.Approve(comments);

        if (_steps.All(x => x.Status == ApprovalStepStatus.Approved))
        {
            IsCompleted = true;
            CompletedAtUtc = DateTime.UtcNow;
        }
    }

    public void RejectCurrentStep(
        Guid employeeId,
        string? comments = null)
    {
        var step = GetCurrentStep();

        if (step.ApproverEmployeeId != employeeId)
            throw new ApprovalAuthorizationException(
                "Only the currently assigned approver can reject this step.");

        step.Reject(comments);

        IsRejected = true;
        CompletedAtUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// Closes a pending chain without a decision. Used when the PPMP leaves the
    /// approval flow, for example when it is returned for revision.
    /// Calling it on a closed chain does nothing, so a retry is safe.
    /// </summary>
    public bool Cancel()
    {
        if (!IsActive)
            return false;

        IsCancelled = true;
        CompletedAtUtc = DateTime.UtcNow;

        return true;
    }
}
