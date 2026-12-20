using Approvals.Application.DTOs.Approvals;
using Approvals.Application.Exceptions;
using Approvals.Application.Interfaces;
using Approvals.Domain.Enums;
using Approvals.Domain.Exceptions;
using Microsoft.Extensions.Logging;
using Planning.Application.Contracts;
using Planning.Application.DTOs.Ppmps;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Coordinates the Planning and Approvals modules for PPMP approvals.
///
/// The two modules have separate DbContexts, so the operations cannot share one
/// database transaction. Instead every operation is idempotent and can be
/// retried safely: if one side is saved and the other fails, a retry completes
/// the missing side instead of leaving a dead end.
///
/// Only standard .NET exceptions cross into Planning.Presentation.
/// </summary>
public sealed class PpmpApprovalCoordinator(
    IPpmpService ppmpService,
    IPpmpApprovalService approvalService,
    IApprovalWorkflowService workflowService,
    PpmpNotificationDispatcher? notifications = null,
    ILogger<PpmpApprovalCoordinator>? logger = null) : IPpmpApprovalCoordinator
{
    private const string DraftStatus = "Draft";
    private const string SubmittedStatus = "Submitted";
    private const string ApprovedStatus = "Approved";
    private const string RejectedStatus = "Rejected";
    private const string ReturnedForRevisionStatus = "ReturnedForRevision";

    public Task<PpmpResponse?> SubmitAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        string? comments = null,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(() => SubmitCoreAsync(
            ppmpId, actorEmployeeId, comments, cancellationToken));
    }

    public Task<PpmpResponse?> ApproveAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        string? comments = null,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(() => ApproveCoreAsync(
            ppmpId, actorEmployeeId, comments, cancellationToken));
    }

    public Task<PpmpResponse?> RejectAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        string? comments = null,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(() => RejectCoreAsync(
            ppmpId, actorEmployeeId, comments, cancellationToken));
    }

    public Task<PpmpResponse?> ReturnForRevisionAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        string? comments = null,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(() => ReturnForRevisionCoreAsync(
            ppmpId, actorEmployeeId, comments, cancellationToken));
    }

    private async Task<PpmpResponse?> SubmitCoreAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        string? comments,
        CancellationToken cancellationToken)
    {
        var ppmp = await ppmpService.GetByIdForIntegrationAsync(
            ppmpId, cancellationToken);

        if (ppmp is null)
            return null;

        var existing = await approvalService.GetByPpmpIdForIntegrationAsync(
            ppmpId, cancellationToken);

        if (existing is not null && !existing.IsCancelled)
        {
            if (existing.IsCompleted)
            {
                // The approval was saved but the PPMP update failed on a
                // previous attempt. The recovery only repairs the PPMP status.
                var repaired = await EnsurePpmpApprovedAsync(
                    ppmp, actorEmployeeId, comments, cancellationToken);

                await NotifySafelyAsync(
                    dispatcher => dispatcher.NotifyFullyApprovedAsync(
                        repaired, existing, actorEmployeeId, cancellationToken),
                    cancellationToken);

                return repaired;
            }

            if (existing.IsRejected)
                throw new InvalidOperationException(
                    "This PPMP has already been rejected.");

            // An open process already covers this submission. Re-dispatching
            // the submission notification is safe because the deduplication
            // key returns the existing row on a retry.
            await NotifySafelyAsync(
                dispatcher => dispatcher.NotifySubmittedAsync(
                    ppmp, existing, actorEmployeeId, cancellationToken),
                cancellationToken);

            return ppmp;
        }

        if (ppmp.Status == SubmittedStatus)
        {
            // A previous submission saved the PPMP but never started the
            // approval. Recovering that is still a submission write, so it is
            // limited to the PPMP's own department.
            if (!await ppmpService.IsWritableByCurrentUserAsync(
                    ppmpId, cancellationToken))
            {
                return null;
            }

            await EnsureActiveWorkflowAsync(
                ppmp.DepartmentId, cancellationToken);
        }
        else
        {
            if (ppmp.Status is not (DraftStatus or ReturnedForRevisionStatus))
                throw new InvalidOperationException(
                    $"Only draft or returned-for-revision PPMPs can be " +
                    $"submitted. Current status: '{ppmp.Status}'.");

            if (!await ppmpService.IsWritableByCurrentUserAsync(
                    ppmpId, cancellationToken))
            {
                return null;
            }

            // Verify the workflow before changing any state, so a missing
            // workflow does not leave the PPMP stuck in Submitted.
            await EnsureActiveWorkflowAsync(
                ppmp.DepartmentId, cancellationToken);

            var submitted = await ppmpService.SubmitAsync(
                ppmpId, actorEmployeeId, comments, cancellationToken);

            if (submitted is null)
                return null;

            ppmp = submitted;
        }

        var started = await approvalService.StartAsync(
            ppmp.Id,
            ppmp.DepartmentId,
            actorEmployeeId,
            cancellationToken);

        await NotifySafelyAsync(
            dispatcher => dispatcher.NotifySubmittedAsync(
                ppmp, started, actorEmployeeId, cancellationToken),
            cancellationToken);

        return ppmp;
    }

    private async Task<PpmpResponse?> ApproveCoreAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        string? comments,
        CancellationToken cancellationToken)
    {
        var ppmp = await ppmpService.GetByIdForIntegrationAsync(
            ppmpId, cancellationToken);

        if (ppmp is null)
            return null;

        EnsureNotRequester(ppmp, actorEmployeeId);

        var approval = await GetRequiredApprovalAsync(
            ppmpId, cancellationToken);

        if (approval.IsCancelled)
            throw new InvalidOperationException(
                "This PPMP approval was cancelled. Submit the PPMP again to " +
                "restart it.");

        if (approval.IsRejected)
            throw new InvalidOperationException(
                "This PPMP has already been rejected.");

        if (approval.IsCompleted)
        {
            // The approval was saved but the PPMP update failed on a previous
            // attempt. Only the approver who recorded the deciding step may
            // finish that recovery.
            EnsureRecordedDecisionByActor(approval, actorEmployeeId);

            var repaired = await EnsurePpmpApprovedAsync(
                ppmp, actorEmployeeId, comments, cancellationToken);

            await NotifySafelyAsync(
                dispatcher => dispatcher.NotifyFullyApprovedAsync(
                    repaired, approval, actorEmployeeId, cancellationToken),
                cancellationToken);

            return repaired;
        }

        if (ppmp.Status != SubmittedStatus)
            throw new InvalidOperationException(
                $"Only submitted PPMPs can be approved. " +
                $"Current status: '{ppmp.Status}'.");

        var decision = await approvalService.ApproveAsync(
            ppmpId,
            actorEmployeeId,
            new ApprovalActionRequest { Comments = comments },
            cancellationToken);

        // Intermediate steps must never approve the whole PPMP. The next
        // assigned approver is notified that the step is now theirs.
        if (!decision.IsCompleted)
        {
            await NotifySafelyAsync(
                dispatcher => dispatcher.NotifyStepCompletedAsync(
                    ppmp, decision, actorEmployeeId, cancellationToken),
                cancellationToken);

            return ppmp;
        }

        var fullyApproved = await EnsurePpmpApprovedAsync(
            ppmp, actorEmployeeId, comments, cancellationToken);

        await NotifySafelyAsync(
            dispatcher => dispatcher.NotifyFullyApprovedAsync(
                fullyApproved, decision, actorEmployeeId, cancellationToken),
            cancellationToken);

        return fullyApproved;
    }

    private async Task<PpmpResponse?> RejectCoreAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        string? comments,
        CancellationToken cancellationToken)
    {
        var ppmp = await ppmpService.GetByIdForIntegrationAsync(
            ppmpId, cancellationToken);

        if (ppmp is null)
            return null;

        EnsureNotRequester(ppmp, actorEmployeeId);

        var approval = await GetRequiredApprovalAsync(
            ppmpId, cancellationToken);

        if (approval.IsCancelled)
            throw new InvalidOperationException(
                "This PPMP approval was cancelled. Submit the PPMP again to " +
                "restart it.");

        if (approval.IsCompleted)
            throw new InvalidOperationException(
                "This PPMP has already been fully approved.");

        if (approval.IsRejected)
        {
            EnsureRecordedDecisionByActor(approval, actorEmployeeId);

            var repaired = await EnsurePpmpRejectedAsync(
                ppmp, actorEmployeeId, comments, cancellationToken);

            await NotifySafelyAsync(
                dispatcher => dispatcher.NotifyRejectedAsync(
                    repaired, approval, actorEmployeeId, cancellationToken),
                cancellationToken);

            return repaired;
        }

        if (ppmp.Status != SubmittedStatus)
            throw new InvalidOperationException(
                $"Only submitted PPMPs can be rejected. " +
                $"Current status: '{ppmp.Status}'.");

        await approvalService.RejectAsync(
            ppmpId,
            actorEmployeeId,
            new ApprovalActionRequest { Comments = comments },
            cancellationToken);

        var rejected = await EnsurePpmpRejectedAsync(
            ppmp, actorEmployeeId, comments, cancellationToken);

        await NotifySafelyAsync(
            dispatcher => dispatcher.NotifyRejectedAsync(
                rejected, approval, actorEmployeeId, cancellationToken),
            cancellationToken);

        return rejected;
    }

    private async Task<PpmpResponse?> ReturnForRevisionCoreAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        string? comments,
        CancellationToken cancellationToken)
    {
        var ppmp = await ppmpService.GetByIdForIntegrationAsync(
            ppmpId, cancellationToken);

        if (ppmp is null)
            return null;

        // Returning a PPMP is a department-scoped authoring write.
        if (!await ppmpService.IsWritableByCurrentUserAsync(
                ppmpId, cancellationToken))
        {
            return null;
        }

        // Returning is idempotent: a retry after the PPMP was already returned
        // only finishes closing the approval process.
        if (ppmp.Status != ReturnedForRevisionStatus)
        {
            var returned = await ppmpService.ReturnForRevisionAsync(
                ppmpId, actorEmployeeId, comments, cancellationToken);

            if (returned is null)
                return null;

            ppmp = returned;
        }

        // Close any open process so a later decision cannot land on a PPMP
        // that is no longer in approval.
        var approvalBeforeCancel =
            await approvalService.GetByPpmpIdForIntegrationAsync(
                ppmpId, cancellationToken);

        var cancelled = await approvalService.CancelActiveAsync(
            ppmpId, actorEmployeeId, comments, cancellationToken);

        await NotifySafelyAsync(
            dispatcher => dispatcher.NotifyReturnedForRevisionAsync(
                ppmp,
                cancelled ?? approvalBeforeCancel,
                actorEmployeeId,
                cancellationToken),
            cancellationToken);

        // Only approvers whose step was still pending are told that the
        // approval chain was cancelled, and only when the process was actually
        // open (a retry of the same return must not create new notifications).
        if (approvalBeforeCancel is
            { IsCompleted: false, IsRejected: false, IsCancelled: false })
        {
            await NotifySafelyAsync(
                dispatcher => dispatcher.NotifyApprovalCancelledAsync(
                    ppmp,
                    approvalBeforeCancel,
                    actorEmployeeId,
                    cancellationToken),
                cancellationToken);
        }

        return ppmp;
    }

    /// <summary>
    /// A requester must never decide their own PPMP, even when they are
    /// assigned as an approver in the workflow.
    /// </summary>
    private static void EnsureNotRequester(
        PpmpResponse ppmp,
        Guid actorEmployeeId)
    {
        if (ppmp.CreatedByEmployeeId == actorEmployeeId)
            throw new UnauthorizedAccessException(
                "An employee cannot approve or reject their own PPMP.");
    }

    /// <summary>
    /// Reconciliation only repairs the PPMP status when a decision was already
    /// recorded. The actor must be the approver who recorded the most recent
    /// decision step, so the recovery path cannot be used as an approval
    /// command by an unassigned employee.
    /// </summary>
    private static void EnsureRecordedDecisionByActor(
        PpmpApprovalResponse approval,
        Guid actorEmployeeId)
    {
        var decidingStep = approval.Steps
            .Where(step => step.Status is
                ApprovalStepStatus.Approved or ApprovalStepStatus.Rejected)
            .OrderByDescending(step => step.SequenceOrder)
            .FirstOrDefault();

        if (decidingStep is null ||
            decidingStep.ApproverEmployeeId != actorEmployeeId)
        {
            throw new UnauthorizedAccessException(
                "Only the approver who recorded the decision can complete " +
                "this PPMP.");
        }
    }

    private async Task EnsureActiveWorkflowAsync(
        Guid departmentId,
        CancellationToken cancellationToken)
    {
        var workflows = await workflowService.GetByDepartmentForIntegrationAsync(
            departmentId,
            ApprovalType.Ppmp,
            cancellationToken);

        var activeWorkflow = workflows
            .Where(workflow => workflow.IsActive)
            .OrderBy(workflow => workflow.CreatedAtUtc)
            .ThenBy(workflow => workflow.Id)
            .FirstOrDefault();

        if (activeWorkflow is null)
        {
            await NotifySafelyAsync(
                dispatcher => dispatcher.NotifyMissingWorkflowAsync(
                    departmentId, cancellationToken),
                cancellationToken);
            throw new InvalidOperationException(
                "No active PPMP approval workflow is configured for this department.");
        }

        if (notifications is null)
            return;

        var hasValidApprover = true;

        try
        {
            hasValidApprover = await notifications.HasValidApproverAsync(
                activeWorkflow, cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger?.LogWarning(
                exception,
                "Failed to validate PPMP approval workflow {WorkflowId}.",
                activeWorkflow.Id);
        }

        if (!hasValidApprover)
        {
            await NotifySafelyAsync(
                dispatcher => dispatcher.NotifyNoValidApproverAsync(
                    activeWorkflow, cancellationToken),
                cancellationToken);
        }
    }

    private async Task<PpmpApprovalResponse> GetRequiredApprovalAsync(
        Guid ppmpId,
        CancellationToken cancellationToken)
    {
        return await approvalService.GetByPpmpIdForIntegrationAsync(
            ppmpId, cancellationToken)
            ?? throw new KeyNotFoundException(
                "Approval has not been started for this PPMP.");
    }

    private async Task<PpmpResponse> EnsurePpmpApprovedAsync(
        PpmpResponse ppmp,
        Guid actorEmployeeId,
        string? comments,
        CancellationToken cancellationToken)
    {
        if (ppmp.Status == ApprovedStatus)
            return ppmp;

        if (ppmp.Status != SubmittedStatus)
            throw new InvalidOperationException(
                $"The approval is complete but the PPMP cannot be approved " +
                $"from status '{ppmp.Status}'.");

        return await ppmpService.ApproveAsync(
            ppmp.Id,
            actorEmployeeId,
            comments,
            cancellationToken)
            ?? throw new KeyNotFoundException("PPMP was not found.");
    }

    private async Task<PpmpResponse> EnsurePpmpRejectedAsync(
        PpmpResponse ppmp,
        Guid actorEmployeeId,
        string? comments,
        CancellationToken cancellationToken)
    {
        if (ppmp.Status == RejectedStatus)
            return ppmp;

        if (ppmp.Status != SubmittedStatus)
            throw new InvalidOperationException(
                $"The approval was rejected but the PPMP cannot be rejected " +
                $"from status '{ppmp.Status}'.");

        return await ppmpService.RejectAsync(
            ppmp.Id,
            actorEmployeeId,
            comments,
            cancellationToken)
            ?? throw new KeyNotFoundException("PPMP was not found.");
    }

    private async Task NotifySafelyAsync(
        Func<PpmpNotificationDispatcher, Task> action,
        CancellationToken cancellationToken)
    {
        if (notifications is null)
            return;

        try
        {
            await action(notifications);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // Notification delivery is downstream of the PPMP transition and
            // must never turn a saved decision into a failed request.
            logger?.LogWarning(
                exception,
                "Failed to dispatch a PPMP notification.");
        }
    }

    /// <summary>
    /// Keeps Approvals-specific exception types inside this adapter. Planning
    /// understands only standard .NET exceptions.
    /// </summary>
    private static async Task<T> ExecuteAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (ApprovalAuthorizationException exception)
        {
            throw new UnauthorizedAccessException(
                exception.Message, exception);
        }
        catch (ApprovalConflictException exception)
        {
            throw new InvalidOperationException(
                exception.Message, exception);
        }
    }
}
