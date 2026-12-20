using Approvals.Application.DTOs.Approvals;
using Approvals.Domain.Enums;
using Notifications.Application.Contracts;
using Notifications.Application.DTOs;
using Notifications.Domain.Enums;
using Planning.Application.DTOs.Ppmps;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Translates PPMP lifecycle events into targeted in-app notifications.
///
/// Scope-locked to PPMP: every notification goes to a specific assigned
/// approver or the PPMP creator. Nothing is ever sent to an entire department
/// or to unrelated modules. The deduplication key for each event is derived
/// from the PPMP, approval process, step and event so retries are idempotent.
/// </summary>
public sealed class PpmpNotificationDispatcher(
    INotificationService notificationService,
    ILogger<PpmpNotificationDispatcher> logger)
{
    public Task NotifySubmittedAsync(
        PpmpResponse ppmp,
        PpmpApprovalResponse approval,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        var step = GetCurrentPendingStep(approval);

        if (step is null)
            return Task.CompletedTask;

        return NotifyAsync(
            ppmp,
            step.ApproverEmployeeId,
            actorEmployeeId,
            NotificationType.PpmpSubmitted,
            NotificationSeverity.Critical,
            "PPMP submitted for approval",
            $"PPMP {ppmp.Code} was submitted and is awaiting your approval.",
            $"ppmp:{ppmp.Id:N}:approval:{approval.Id:N}:submitted:step:{step.SequenceOrder}",
            cancellationToken);
    }

    public Task NotifyStepCompletedAsync(
        PpmpResponse ppmp,
        PpmpApprovalResponse decision,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        var nextStep = GetCurrentPendingStep(decision);

        if (nextStep is null)
            return Task.CompletedTask;

        var completedSequence = decision.Steps
            .Where(step => step.Status == ApprovalStepStatus.Approved)
            .Select(step => step.SequenceOrder)
            .DefaultIfEmpty(0)
            .Max();

        return NotifyAsync(
            ppmp,
            nextStep.ApproverEmployeeId,
            actorEmployeeId,
            NotificationType.PpmpStepCompleted,
            NotificationSeverity.Critical,
            "PPMP approval step completed",
            $"PPMP {ppmp.Code} is now awaiting your approval.",
            $"ppmp:{ppmp.Id:N}:approval:{decision.Id:N}:step:{completedSequence}:next:{nextStep.SequenceOrder}",
            cancellationToken);
    }

    public Task NotifyFullyApprovedAsync(
        PpmpResponse ppmp,
        PpmpApprovalResponse approval,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        return NotifyCreatorAsync(
            ppmp,
            actorEmployeeId,
            NotificationType.PpmpFullyApproved,
            NotificationSeverity.Standard,
            "PPMP fully approved",
            $"PPMP {ppmp.Code} has been fully approved.",
            $"ppmp:{ppmp.Id:N}:approval:{approval.Id:N}:fully-approved",
            cancellationToken);
    }

    public Task NotifyRejectedAsync(
        PpmpResponse ppmp,
        PpmpApprovalResponse approval,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        return NotifyCreatorAsync(
            ppmp,
            actorEmployeeId,
            NotificationType.PpmpRejected,
            NotificationSeverity.Critical,
            "PPMP rejected",
            $"PPMP {ppmp.Code} was rejected.",
            $"ppmp:{ppmp.Id:N}:approval:{approval.Id:N}:rejected",
            cancellationToken);
    }

    public Task NotifyReturnedForRevisionAsync(
        PpmpResponse ppmp,
        PpmpApprovalResponse? approval,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        var approvalKey = approval is null ? "none" : approval.Id.ToString("N");

        return NotifyCreatorAsync(
            ppmp,
            actorEmployeeId,
            NotificationType.PpmpReturned,
            NotificationSeverity.Critical,
            "PPMP returned for revision",
            $"PPMP {ppmp.Code} was returned for revision.",
            $"ppmp:{ppmp.Id:N}:approval:{approvalKey}:returned",
            cancellationToken);
    }

    /// <summary>
    /// Silent audit notifications for the approvers whose pending step was
    /// closed because the approval process left the workflow.
    /// </summary>
    public async Task NotifyApprovalCancelledAsync(
        PpmpResponse ppmp,
        PpmpApprovalResponse approval,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        var pendingSteps = approval.Steps
            .Where(step => step.Status == ApprovalStepStatus.Pending)
            .OrderBy(step => step.SequenceOrder)
            .ToArray();

        foreach (var step in pendingSteps)
        {
            await NotifyAsync(
                ppmp,
                step.ApproverEmployeeId,
                actorEmployeeId,
                NotificationType.PpmpCancelled,
                NotificationSeverity.Audit,
                "PPMP approval cancelled",
                $"The approval for PPMP {ppmp.Code} was cancelled.",
                $"ppmp:{ppmp.Id:N}:approval:{approval.Id:N}:cancelled:step:{step.SequenceOrder}",
                cancellationToken);
        }
    }

    private Task NotifyCreatorAsync(
        PpmpResponse ppmp,
        Guid actorEmployeeId,
        NotificationType type,
        NotificationSeverity severity,
        string title,
        string message,
        string deduplicationKey,
        CancellationToken cancellationToken)
    {
        if (ppmp.CreatedByEmployeeId is not Guid creatorEmployeeId ||
            creatorEmployeeId == Guid.Empty)
        {
            return Task.CompletedTask;
        }

        return NotifyAsync(
            ppmp,
            creatorEmployeeId,
            actorEmployeeId,
            type,
            severity,
            title,
            message,
            deduplicationKey,
            cancellationToken);
    }

    private async Task NotifyAsync(
        PpmpResponse ppmp,
        Guid recipientEmployeeId,
        Guid actorEmployeeId,
        NotificationType type,
        NotificationSeverity severity,
        string title,
        string message,
        string deduplicationKey,
        CancellationToken cancellationToken)
    {
        if (recipientEmployeeId == Guid.Empty ||
            recipientEmployeeId == actorEmployeeId)
        {
            // Never notify the person who performed the action.
            return;
        }

        try
        {
            await notificationService.CreateAsync(
                new NotificationMessage(
                    recipientEmployeeId,
                    ppmp.DepartmentId,
                    type,
                    severity,
                    title,
                    message,
                    $"/planning/ppmps/{ppmp.Id}",
                    deduplicationKey),
                cancellationToken);
        }
        catch (Exception exception)
        {
            // The PPMP transition has already been saved by its own module.
            // Notification delivery is retried by the idempotent coordinator
            // path and must not turn a successful decision into an error.
            logger.LogWarning(
                exception,
                "Failed to create PPMP notification {Type} for PPMP {PpmpId}.",
                type,
                ppmp.Id);
        }
    }

    private static PpmpApprovalStepResponse? GetCurrentPendingStep(
        PpmpApprovalResponse approval)
    {
        return approval.Steps
            .Where(step => step.Status == ApprovalStepStatus.Pending)
            .OrderBy(step => step.SequenceOrder)
            .FirstOrDefault();
    }
}
