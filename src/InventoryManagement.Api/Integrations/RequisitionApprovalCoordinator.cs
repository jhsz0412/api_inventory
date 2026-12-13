using Approvals.Application.DTOs.Approvals;
using Approvals.Application.Interfaces;
using Approvals.Domain.Exceptions;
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
    IApprovalWorkflowService workflowService)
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
        var requisition = await requisitionService.GetByIdForIntegrationAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        if (requisition.Status is not (DraftStatus or SubmittedStatus))
            throw new InvalidOperationException(
                $"Only draft or submitted requisitions can be submitted. " +
                $"Current status: '{requisition.Status}'.");

        var existingApproval =
            await approvalService.GetByRequisitionIdAsync(
                requisitionId,
                cancellationToken);

        if (requisition.Status == DraftStatus)
        {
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
            // because the requisition is no longer a draft.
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
            // previous attempt. Complete the missing side instead of failing.
            var reconciled = await EnsureRequisitionApprovedAsync(
                requisition,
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

        // Intermediate steps must never approve the whole requisition.
        if (!approval.IsCompleted)
            return new { approval };

        var updatedRequisition = await EnsureRequisitionApprovedAsync(
            requisition,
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
            // previous attempt. Complete the missing side instead of failing.
            var reconciled = await EnsureRequisitionRejectedAsync(
                requisition,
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

    private async Task EnsureActiveWorkflowAsync(
        Guid departmentId,
        CancellationToken cancellationToken)
    {
        var workflows = await workflowService.GetByDepartmentAsync(
            departmentId,
            cancellationToken);

        if (!workflows.Any(workflow => workflow.IsActive))
            throw new InvalidOperationException(
                "No active approval workflow is configured for this department.");
    }

    private async Task<RequisitionApprovalResponse> GetRequiredApprovalAsync(
        Guid requisitionId,
        CancellationToken cancellationToken)
    {
        return await approvalService.GetByRequisitionIdAsync(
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
}
