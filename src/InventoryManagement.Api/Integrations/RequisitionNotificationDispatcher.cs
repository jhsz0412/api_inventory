using Approvals.Application.Contracts;
using Approvals.Application.DTOs.Approvals;
using Approvals.Application.DTOs.Workflows;
using Notifications.Application.Contracts;
using Requisitions.Application.DTOs;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Translates Requisition lifecycle events into targeted in-app notifications
/// using the shared approval notification dispatcher.
/// </summary>
public sealed class RequisitionNotificationDispatcher
{
    private readonly ApprovalNotificationDispatcher _dispatcher;

    public RequisitionNotificationDispatcher(
        INotificationService notificationService,
        ILogger<RequisitionNotificationDispatcher>? logger = null,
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
        RequisitionResponse requisition,
        RequisitionApprovalResponse approval,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        return _dispatcher.NotifySubmittedAsync(
            CreateSubject(requisition),
            approval.Id,
            MapSteps(approval),
            actorEmployeeId,
            cancellationToken);
    }

    public Task NotifyStepCompletedAsync(
        RequisitionResponse requisition,
        RequisitionApprovalResponse decision,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        return _dispatcher.NotifyStepCompletedAsync(
            CreateSubject(requisition),
            decision.Id,
            MapSteps(decision),
            actorEmployeeId,
            cancellationToken);
    }

    public Task NotifyFullyApprovedAsync(
        RequisitionResponse requisition,
        RequisitionApprovalResponse approval,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        return _dispatcher.NotifyFullyApprovedAsync(
            CreateSubject(requisition),
            approval.Id,
            actorEmployeeId,
            cancellationToken);
    }

    public Task NotifyRejectedAsync(
        RequisitionResponse requisition,
        RequisitionApprovalResponse approval,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        return _dispatcher.NotifyRejectedAsync(
            CreateSubject(requisition),
            approval.Id,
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
            ApprovalNotificationEntityKind.Requisition,
            cancellationToken: cancellationToken);
    }

    private static ApprovalNotificationSubject CreateSubject(
        RequisitionResponse requisition) =>
        new(
            ApprovalNotificationEntityKind.Requisition,
            requisition.Id,
            requisition.DepartmentId,
            requisition.RequestedByEmployeeId,
            requisition.RequisitionNumber);

    private static ApprovalNotificationStep[] MapSteps(
        RequisitionApprovalResponse approval) =>
        approval.Steps
            .Select(step => new ApprovalNotificationStep(
                step.ApproverEmployeeId,
                step.SequenceOrder,
                step.Status))
            .ToArray();
}
