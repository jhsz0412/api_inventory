using Approvals.Application.Contracts;
using Approvals.Application.DTOs.Approvals;
using Approvals.Application.DTOs.Workflows;
using Notifications.Application.Contracts;
using Notifications.Domain.Enums;
using Planning.Application.DTOs.Ppmps;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Translates PPMP lifecycle events into targeted in-app notifications using
/// the shared approval notification dispatcher.
/// </summary>
public sealed class PpmpNotificationDispatcher
{
    private readonly ApprovalNotificationDispatcher _dispatcher;

    public PpmpNotificationDispatcher(
        INotificationService notificationService,
        ILogger<PpmpNotificationDispatcher>? logger = null,
        INotificationRoleRecipientDirectory? roleRecipientDirectory = null,
        IApprovalOrganizationDirectory? organizationDirectory = null)
    {
        _dispatcher = new ApprovalNotificationDispatcher(
            notificationService,
            roleRecipientDirectory,
            organizationDirectory,
            logger);
    }

    public Task NotifySubmittedAsync(
        PpmpResponse ppmp,
        PpmpApprovalResponse approval,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        return _dispatcher.NotifySubmittedAsync(
            CreateSubject(ppmp),
            approval.Id,
            MapSteps(approval),
            actorEmployeeId,
            cancellationToken);
    }

    public Task NotifyStepCompletedAsync(
        PpmpResponse ppmp,
        PpmpApprovalResponse decision,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        return _dispatcher.NotifyStepCompletedAsync(
            CreateSubject(ppmp),
            decision.Id,
            MapSteps(decision),
            actorEmployeeId,
            cancellationToken);
    }

    public Task NotifyFullyApprovedAsync(
        PpmpResponse ppmp,
        PpmpApprovalResponse approval,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        return _dispatcher.NotifyFullyApprovedAsync(
            CreateSubject(ppmp),
            approval.Id,
            actorEmployeeId,
            cancellationToken);
    }

    public Task NotifyRejectedAsync(
        PpmpResponse ppmp,
        PpmpApprovalResponse approval,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        return _dispatcher.NotifyRejectedAsync(
            CreateSubject(ppmp),
            approval.Id,
            actorEmployeeId,
            cancellationToken);
    }

    public Task NotifyReturnedForRevisionAsync(
        PpmpResponse ppmp,
        PpmpApprovalResponse? approval,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        return _dispatcher.NotifyReturnedAsync(
            CreateSubject(ppmp),
            approval?.Id,
            actorEmployeeId,
            cancellationToken);
    }

    public Task NotifyApprovalCancelledAsync(
        PpmpResponse ppmp,
        PpmpApprovalResponse approval,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        return _dispatcher.NotifyApprovalCancelledAsync(
            CreateSubject(ppmp),
            approval.Id,
            MapSteps(approval),
            actorEmployeeId,
            cancellationToken);
    }

    public Task<bool> HasValidApproverAsync(
        ApprovalWorkflowResponse workflow,
        CancellationToken cancellationToken = default)
    {
        return _dispatcher.HasValidApproverAsync(workflow, cancellationToken);
    }

    public Task NotifyNoValidApproverAsync(
        ApprovalWorkflowResponse workflow,
        CancellationToken cancellationToken = default)
    {
        return _dispatcher.NotifyNoValidApproverAsync(
            workflow,
            ApprovalNotificationEntityKind.Ppmp,
            cancellationToken: cancellationToken);
    }

    public Task NotifyMissingWorkflowAsync(
        Guid departmentId,
        CancellationToken cancellationToken = default) =>
        _dispatcher.NotifyAdministratorsAsync(
            departmentId,
            NotificationType.PpmpApprovalWorkflowMissing,
            "PPMP approval workflow is missing",
            $"Department {departmentId} has no active PPMP approval workflow.",
            $"ppmp:department:{departmentId:N}:workflow-missing",
            cancellationToken);

    private static ApprovalNotificationSubject CreateSubject(PpmpResponse ppmp) =>
        new(
            ApprovalNotificationEntityKind.Ppmp,
            ppmp.Id,
            ppmp.DepartmentId,
            ppmp.CreatedByEmployeeId,
            ppmp.Code);

    private static ApprovalNotificationStep[] MapSteps(
        PpmpApprovalResponse approval) =>
        approval.Steps
            .Select(step => new ApprovalNotificationStep(
                step.ApproverEmployeeId,
                step.SequenceOrder,
                step.Status))
            .ToArray();
}
