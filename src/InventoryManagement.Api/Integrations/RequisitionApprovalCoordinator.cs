using Approvals.Application.DTOs.Approvals;
using Approvals.Application.Exceptions;
using Approvals.Application.Interfaces;
using Approvals.Domain.Enums;
using Approvals.Domain.Exceptions;
using Microsoft.Extensions.Logging;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Coordinates the Requisitions and Approvals modules. This is the single
/// entry point for requisition approval and cancellation, so the
/// requisition lifecycle status and the approval process always move together.
///
/// The API shares one transaction across the two modules and publishes
/// lifecycle notifications after the transition commits.
/// </summary>
public sealed class RequisitionApprovalCoordinator(
    IRequisitionService requisitionService,
    IRequisitionApprovalService approvalService,
    IApprovalWorkflowService workflowService,
    RequisitionNotificationDispatcher? notifications = null,
    ILogger<RequisitionApprovalCoordinator>? logger = null,
    RequisitionApprovalUnitOfWork? unitOfWork = null)
{
    private const string DraftStatus = "Draft";
    private const string SubmittedStatus = "Submitted";
    private const string ApprovedStatus = "Approved";
    private const string RejectedStatus = "Rejected";
    private const string ReturnedStatus = "Returned";
    private const string CancelledStatus = "Cancelled";

    public Task<object?> SubmitAsync(
        Guid requisitionId,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(requisitionId,
            pending => SubmitCoreAsync(requisitionId, actorEmployeeId, pending, cancellationToken),
            cancellationToken);

    private async Task<object?> SubmitCoreAsync(
        Guid requisitionId,
        Guid actorEmployeeId,
        List<Func<RequisitionNotificationDispatcher, Task>> pending,
        CancellationToken cancellationToken)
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

        if (requisition.Status is not (DraftStatus or ReturnedStatus or SubmittedStatus))
            throw new InvalidOperationException(
                $"Only draft, returned or submitted requisitions can be submitted. " +
                $"Current status: '{requisition.Status}'.");

        var existingApproval =
            await approvalService.GetByRequisitionIdForIntegrationAsync(
                requisitionId,
                cancellationToken);

        if (requisition.Status is DraftStatus or ReturnedStatus)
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
                requisition, cancellationToken);

            var submitted = await requisitionService.SubmitAsync(
                requisitionId,
                cancellationToken);

            if (submitted is null)
                return null;

            requisition = submitted;
        }
        else if (existingApproval is null or { IsCancelled: true })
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
                requisition, cancellationToken);
        }

        var approval = existingApproval is { IsCancelled: false }
            ? existingApproval
            : await approvalService.StartAsync(
                requisition.Id,
                requisition.DepartmentId,
                actorEmployeeId,
                cancellationToken);

        if (!approval.IsCompleted && !approval.IsRejected && !approval.IsCancelled)
        {
            pending.Add(dispatcher => dispatcher.NotifyPendingApproverAsync(
                requisition, approval, actorEmployeeId, cancellationToken));
        }

        return new { requisition, approval };
    }

    public Task<object?> ApproveAsync(
        Guid requisitionId,
        Guid actorEmployeeId,
        ApprovalActionRequest request,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(requisitionId,
            pending => ApproveCoreAsync(requisitionId, actorEmployeeId, request, pending, cancellationToken),
            cancellationToken);

    private async Task<object?> ApproveCoreAsync(
        Guid requisitionId,
        Guid actorEmployeeId,
        ApprovalActionRequest request,
        List<Func<RequisitionNotificationDispatcher, Task>> pending,
        CancellationToken cancellationToken)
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
        EnsureApprovalRound(approval, request);

        if (approval.IsCancelled)
            throw new InvalidOperationException("This approval process is closed.");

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

            pending.Add(
                dispatcher => dispatcher.NotifyFullyApprovedAsync(
                    reconciled, approval, actorEmployeeId, cancellationToken));

            return new { approval, requisition = reconciled };
        }

        if (requisition.Status != SubmittedStatus)
            throw new InvalidOperationException(
                $"Only submitted requisitions can be approved. " +
                $"Current status: '{requisition.Status}'.");

        var lastApproved = approval.Steps.Where(step => step.Status == ApprovalStepStatus.Approved)
            .MaxBy(step => step.SequenceOrder);
        if (lastApproved?.ApproverEmployeeId != actorEmployeeId)
        {
            approval = await approvalService.ApproveAsync(
                requisitionId, actorEmployeeId, request, cancellationToken);
        }

        // Intermediate steps must never approve the whole requisition. Only
        // the next assigned approver is notified that the step is now theirs.
        if (!approval.IsCompleted)
        {
            pending.Add(dispatcher => dispatcher.NotifyPendingApproverAsync(
                requisition, approval, actorEmployeeId, cancellationToken));

            return new { approval };
        }

        var updatedRequisition = await EnsureRequisitionApprovedAsync(
            requisition,
            cancellationToken);

        pending.Add(
            dispatcher => dispatcher.NotifyFullyApprovedAsync(
                updatedRequisition, approval, actorEmployeeId, cancellationToken));

        return new
        {
            approval,
            requisition = updatedRequisition
        };
    }

    public Task<object?> RejectAsync(
        Guid requisitionId,
        Guid actorEmployeeId,
        ApprovalActionRequest request,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(requisitionId,
            pending => RejectCoreAsync(requisitionId, actorEmployeeId, request, pending, cancellationToken),
            cancellationToken);

    private async Task<object?> RejectCoreAsync(
        Guid requisitionId,
        Guid actorEmployeeId,
        ApprovalActionRequest request,
        List<Func<RequisitionNotificationDispatcher, Task>> pending,
        CancellationToken cancellationToken)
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
        EnsureApprovalRound(approval, request);

        if (approval.IsCancelled)
            throw new InvalidOperationException("This approval process is closed.");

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

            pending.Add(
                dispatcher => dispatcher.NotifyRejectedAsync(
                    reconciled, approval, actorEmployeeId, cancellationToken));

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

        pending.Add(
            dispatcher => dispatcher.NotifyRejectedAsync(
                updatedRequisition, approval, actorEmployeeId, cancellationToken));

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
                "An employee cannot decide the approval of their own requisition.");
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
        RequisitionResponse requisition,
        CancellationToken cancellationToken)
    {
        var workflows = await workflowService.GetByDepartmentForIntegrationAsync(
            requisition.DepartmentId, ApprovalType.Requisition, cancellationToken);
        var workflow = workflows.Where(candidate => candidate.IsActive)
            .OrderBy(candidate => candidate.CreatedAtUtc)
            .ThenBy(candidate => candidate.Id)
            .FirstOrDefault();

        if (workflow is null)
        {
            await NotifySafelyAsync(dispatcher => dispatcher.NotifyMissingWorkflowAsync(
                requisition.DepartmentId, cancellationToken), cancellationToken);
            throw new InvalidOperationException(
                "No active approval workflow is configured for this department.");
        }

        var first = workflow.Steps.OrderBy(step => step.SequenceOrder).FirstOrDefault();
        if (notifications is null || await notifications.IsValidApproverAsync(
                requisition, first?.ApproverEmployeeId, cancellationToken))
            return;

        await NotifySafelyAsync(dispatcher => dispatcher.NotifyNoValidApproverAsync(
            workflow, cancellationToken), cancellationToken);
        throw new InvalidOperationException(
            "The current workflow step has no valid approver.");
    }

    private static void EnsureApprovalRound(
        RequisitionApprovalResponse approval, ApprovalActionRequest request)
    {
        if (request.ApprovalId is Guid expectedId && approval.Id != expectedId)
            throw new ApprovalConflictException("The approval changed. Reload the requisition and try again.");
    }

    public Task<object?> ReturnAsync(
        Guid requisitionId, Guid actorEmployeeId, ApprovalActionRequest request,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync<object?>(requisitionId, async pending =>
        {
            var requisition = await requisitionService.GetByIdForIntegrationAsync(
                requisitionId, cancellationToken);
            if (requisition is null)
                return null;

            EnsureNotRequester(requisition, actorEmployeeId);
            var approval = await GetRequiredApprovalAsync(requisitionId, cancellationToken);
            EnsureApprovalRound(approval, request);

            if (requisition.Status == ReturnedStatus)
            {
                if (!approval.Steps.Any(step => step.Status == ApprovalStepStatus.Returned &&
                        step.ApproverEmployeeId == actorEmployeeId))
                    throw new ApprovalAuthorizationException("Only the approver who returned this requisition can retry the decision.");
            }
            else
            {
                if (requisition.Status != SubmittedStatus)
                    throw new InvalidOperationException("Only submitted requisitions can be returned.");

                approval = await approvalService.ReturnAsync(
                    requisitionId, actorEmployeeId, request, cancellationToken);
                requisition = await requisitionService.ReturnForRevisionAsync(requisitionId, cancellationToken)
                    ?? throw new KeyNotFoundException("Requisition was not found.");
            }

            pending.Add(dispatcher => dispatcher.NotifyReturnedAsync(
                requisition, approval, actorEmployeeId, cancellationToken));
            return (object)new { requisition, approval };
        }, cancellationToken);

    public Task<RequisitionResponse?> CancelAsync(
        Guid requisitionId, Guid actorEmployeeId, CancellationToken cancellationToken = default) =>
        ExecuteAsync<RequisitionResponse?>(requisitionId, async pending =>
        {
            if (!await requisitionService.IsWritableByCurrentUserAsync(requisitionId, cancellationToken))
                return null;

            var requisition = await requisitionService.GetByIdForIntegrationAsync(
                requisitionId, cancellationToken);
            if (requisition is null)
                return null;

            var approval = await approvalService.GetByRequisitionIdForIntegrationAsync(
                requisitionId, cancellationToken);

            if ((requisition.Status is SubmittedStatus or CancelledStatus) &&
                approval is { IsCancelled: false, IsCompleted: false, IsRejected: false })
            {
                approval = await approvalService.CancelAsync(
                    requisitionId, actorEmployeeId, cancellationToken);
            }

            if (requisition.Status == SubmittedStatus &&
                approval is ({ IsCompleted: true } or { IsRejected: true }))
                throw new InvalidOperationException("A recorded approval decision must be completed before cancellation.");

            var cancelled = await requisitionService.CancelAsync(requisitionId, cancellationToken);
            if (cancelled is null)
                throw new KeyNotFoundException("Requisition was not found.");

            pending.Add(dispatcher => dispatcher.NotifyCancelledAsync(
                cancelled, approval, actorEmployeeId, cancellationToken));
            return cancelled;
        }, cancellationToken);

    private async Task<T> ExecuteAsync<T>(
        Guid requisitionId,
        Func<List<Func<RequisitionNotificationDispatcher, Task>>, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        var pending = new List<Func<RequisitionNotificationDispatcher, Task>>();
        var result = unitOfWork is null
            ? await operation(pending)
            : await unitOfWork.ExecuteAsync(requisitionId, () => operation(pending), cancellationToken);

        foreach (var notify in pending)
            await NotifySafelyAsync(notify, cancellationToken);

        return result;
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
