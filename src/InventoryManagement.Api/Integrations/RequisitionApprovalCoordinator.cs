using Approvals.Application.DTOs.Approvals;
using Approvals.Application.Interfaces;
using Approvals.Domain.Enums;
using Approvals.Domain.Exceptions;
using Microsoft.Extensions.Logging;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Coordinates the Requisitions and Approvals modules. This is the single
/// entry point for submitting, approving, and rejecting a requisition, so the
/// requisition lifecycle status and the approval process always move together.
///
/// The two modules have separate DbContexts, so the operations cannot share one
/// database transaction. Instead, every operation is idempotent and can be
/// retried safely: if one side is saved and the other fails, a retry completes
/// the missing side instead of leaving a dead end.
/// </summary>
public sealed class RequisitionApprovalCoordinator(
    IRequisitionService requisitionService,
    IRequisitionApprovalService approvalService,
    IApprovalWorkflowService workflowService,
    RequisitionNotificationDispatcher? notifications = null,
    ILogger<RequisitionApprovalCoordinator>? logger = null)
{
    private const string DraftStatus = "Draft";
    private const string SubmittedStatus = "Submitted";
    private const string ApprovedStatus = "Approved";
    private const string RejectedStatus = "Rejected";

    public async Task<object?> SubmitAsync(
        Guid requisitionId,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        // Submission retries return requisition and approval details, so the
        // initial lookup must use the caller-facing, department-scoped read.
        // It also preserves assigned-approver and data.global.read visibility.
        // Unauthorized callers see the same result as a missing requisition.
        var requisition = await requisitionService.GetByIdAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        if (requisition.Status is not (DraftStatus or SubmittedStatus))
            throw new InvalidOperationException(
                $"Only draft or submitted requisitions can be submitted. " +
                $"Current status: '{requisition.Status}'.");

        var existingApproval =
            await approvalService.GetByRequisitionIdForIntegrationAsync(
                requisitionId,
                cancellationToken);

        if (requisition.Status == DraftStatus)
        {
            // Submitting is a department-scoped authoring write. Read
            // visibility from data.global.read or an approval assignment
            // never authorizes it.
            if (!await requisitionService.IsWritableByCurrentUserAsync(
                    requisitionId,
                    cancellationToken))
            {
                return null;
            }

            // Verify the workflow before changing any state, so a missing
            // workflow does not leave the requisition stuck in Submitted.
            await EnsureActiveWorkflowAsync(
                requisition.DepartmentId,
                cancellationToken);

            var submitted = await requisitionService.SubmitAsync(
                requisitionId,
                cancellationToken);

            if (submitted is null)
                return null;

            requisition = submitted;
        }
        else if (existingApproval is null)
        {
            // A previous submit saved the requisition but failed to start the
            // approval. Retrying initializes the approval instead of failing
            // because the requisition is no longer a draft. Starting the
            // approval is still part of the submission write, so it is
            // limited to the requisition's own department.
            if (!await requisitionService.IsWritableByCurrentUserAsync(
                    requisitionId,
                    cancellationToken))
            {
                return null;
            }

            await EnsureActiveWorkflowAsync(
                requisition.DepartmentId,
                cancellationToken);
        }

        var approval = existingApproval
            ?? await approvalService.StartAsync(
                requisition.Id,
                requisition.DepartmentId,
                actorEmployeeId,
                cancellationToken);

        if (!approval.IsCompleted && !approval.IsRejected)
        {
            await NotifySafelyAsync(
                dispatcher => dispatcher.NotifySubmittedAsync(
                    requisition, approval, actorEmployeeId, cancellationToken),
                cancellationToken);
        }

        return new { requisition, approval };
    }

    public async Task<object?> ApproveAsync(
        Guid requisitionId,
        Guid actorEmployeeId,
        ApprovalActionRequest request,
        CancellationToken cancellationToken = default)
    {
        var requisition = await requisitionService.GetByIdForIntegrationAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        EnsureNotRequester(requisition, actorEmployeeId);

        var approval = await GetRequiredApprovalAsync(
            requisitionId,
            cancellationToken);

        if (approval.IsRejected)
            throw new InvalidOperationException(
                "This requisition has already been rejected.");

        if (approval.IsCompleted)
        {
            // The approval was saved but the requisition update failed on a
            // previous attempt. Only the approver who recorded the deciding
            // step may finish that recovery, so the path cannot be used as an
            // approval command by an unassigned employee.
            EnsureRecordedDecisionByActor(approval, actorEmployeeId);

            var reconciled = await EnsureRequisitionApprovedAsync(
                requisition,
                cancellationToken);

            await NotifySafelyAsync(
                dispatcher => dispatcher.NotifyFullyApprovedAsync(
                    reconciled, approval, actorEmployeeId, cancellationToken),
                cancellationToken);

            return new { approval, requisition = reconciled };
        }

        if (requisition.Status != SubmittedStatus)
            throw new InvalidOperationException(
                $"Only submitted requisitions can be approved. " +
                $"Current status: '{requisition.Status}'.");

        approval = await approvalService.ApproveAsync(
            requisitionId,
            actorEmployeeId,
            request,
            cancellationToken);

        // Intermediate steps must never approve the whole requisition. Only
        // the next assigned approver is notified that the step is now theirs.
        if (!approval.IsCompleted)
        {
            await NotifySafelyAsync(
                dispatcher => dispatcher.NotifyStepCompletedAsync(
                    requisition, approval, actorEmployeeId, cancellationToken),
                cancellationToken);

            return new { approval };
        }

        var updatedRequisition = await EnsureRequisitionApprovedAsync(
            requisition,
            cancellationToken);

        await NotifySafelyAsync(
            dispatcher => dispatcher.NotifyFullyApprovedAsync(
                updatedRequisition, approval, actorEmployeeId, cancellationToken),
            cancellationToken);

        return new
        {
            approval,
            requisition = updatedRequisition
        };
    }

    public async Task<object?> RejectAsync(
        Guid requisitionId,
        Guid actorEmployeeId,
        ApprovalActionRequest request,
        CancellationToken cancellationToken = default)
    {
        var requisition = await requisitionService.GetByIdForIntegrationAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        EnsureNotRequester(requisition, actorEmployeeId);

        var approval = await GetRequiredApprovalAsync(
            requisitionId,
            cancellationToken);

        if (approval.IsCompleted)
            throw new InvalidOperationException(
                "This requisition has already been fully approved.");

        if (approval.IsRejected)
        {
            // The rejection was saved but the requisition update failed on a
            // previous attempt. Only the approver who recorded the rejection
            // may finish that recovery.
            EnsureRecordedDecisionByActor(approval, actorEmployeeId);

            var reconciled = await EnsureRequisitionRejectedAsync(
                requisition,
                cancellationToken);

            await NotifySafelyAsync(
                dispatcher => dispatcher.NotifyRejectedAsync(
                    reconciled, approval, actorEmployeeId, cancellationToken),
                cancellationToken);

            return new { approval, requisition = reconciled };
        }

        if (requisition.Status != SubmittedStatus)
            throw new InvalidOperationException(
                $"Only submitted requisitions can be rejected. " +
                $"Current status: '{requisition.Status}'.");

        approval = await approvalService.RejectAsync(
            requisitionId,
            actorEmployeeId,
            request,
            cancellationToken);

        var updatedRequisition = await EnsureRequisitionRejectedAsync(
            requisition,
            cancellationToken);

        await NotifySafelyAsync(
            dispatcher => dispatcher.NotifyRejectedAsync(
                updatedRequisition, approval, actorEmployeeId, cancellationToken),
            cancellationToken);

        return new
        {
            approval,
            requisition = updatedRequisition
        };
    }

    /// <summary>
    /// A requester must never decide their own requisition, even when they are
    /// assigned as an approver in the workflow.
    /// </summary>
    private static void EnsureNotRequester(
        RequisitionResponse requisition,
        Guid actorEmployeeId)
    {
        if (requisition.RequestedByEmployeeId == actorEmployeeId)
            throw new ApprovalAuthorizationException(
                "An employee cannot approve or reject their own requisition.");
    }

    /// <summary>
    /// Reconciliation only repairs the requisition status when a decision was
    /// already recorded. The actor must be the approver who recorded the most
    /// recent decision step. This keeps an unassigned employee from using the
    /// recovery path to approve or reject a requisition, and it never changes
    /// a recorded decision.
    /// </summary>
    private static void EnsureRecordedDecisionByActor(
        RequisitionApprovalResponse approval,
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
            throw new ApprovalAuthorizationException(
                "Only the approver who recorded the decision can complete " +
                "this requisition.");
        }
    }

    private async Task EnsureActiveWorkflowAsync(
        Guid departmentId,
        CancellationToken cancellationToken)
    {
        var workflows = await workflowService.GetByDepartmentForIntegrationAsync(
            departmentId,
            ApprovalType.Requisition,
            cancellationToken);

        var activeWorkflow = workflows
            .Where(workflow => workflow.IsActive)
            .OrderBy(workflow => workflow.CreatedAtUtc)
            .ThenBy(workflow => workflow.Id)
            .FirstOrDefault();

        if (activeWorkflow is null)
            throw new InvalidOperationException(
                "No active approval workflow is configured for this department.");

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
                "Failed to validate requisition approval workflow {WorkflowId}.",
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

    private async Task<RequisitionApprovalResponse> GetRequiredApprovalAsync(
        Guid requisitionId,
        CancellationToken cancellationToken)
    {
        return await approvalService.GetByRequisitionIdForIntegrationAsync(
            requisitionId,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                "Approval has not been started for this requisition.");
    }

    private async Task<RequisitionResponse> EnsureRequisitionApprovedAsync(
        RequisitionResponse requisition,
        CancellationToken cancellationToken)
    {
        if (requisition.Status == ApprovedStatus)
            return requisition;

        if (requisition.Status != SubmittedStatus)
            throw new InvalidOperationException(
                $"The approval is complete but the requisition cannot be " +
                $"approved from status '{requisition.Status}'.");

        return await requisitionService.ApproveAsync(
            requisition.Id,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                "Requisition was not found.");
    }

    private async Task<RequisitionResponse> EnsureRequisitionRejectedAsync(
        RequisitionResponse requisition,
        CancellationToken cancellationToken)
    {
        if (requisition.Status == RejectedStatus)
            return requisition;

        if (requisition.Status != SubmittedStatus)
            throw new InvalidOperationException(
                $"The approval was rejected but the requisition cannot be " +
                $"rejected from status '{requisition.Status}'.");

        return await requisitionService.RejectAsync(
            requisition.Id,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                "Requisition was not found.");
    }

    private async Task NotifySafelyAsync(
        Func<RequisitionNotificationDispatcher, Task> action,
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
            // Notification delivery is downstream of the requisition
            // transition and must never turn a saved decision into a failed
            // request.
            logger?.LogWarning(
                exception,
                "Failed to dispatch a requisition notification.");
        }
    }
}
