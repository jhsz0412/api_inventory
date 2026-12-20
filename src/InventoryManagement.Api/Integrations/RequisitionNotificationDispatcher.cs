using Approvals.Application.Contracts;
using Approvals.Application.DTOs.Approvals;
using Approvals.Application.DTOs.Workflows;
using Approvals.Domain.Enums;
using Notifications.Application.Contracts;
using Notifications.Domain.Enums;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Translates Requisition lifecycle events into targeted in-app notifications
/// using the shared approval notification dispatcher.
/// </summary>
public sealed class RequisitionNotificationDispatcher
{
    private readonly ApprovalNotificationDispatcher _dispatcher;
    private readonly IApprovalOrganizationDirectory? _organizationDirectory;
    private readonly IProcessingDepartmentDirectory? _processingDepartments;
    private readonly NotificationRecipientDirectory? _recipientDirectory;

    public RequisitionNotificationDispatcher(
        INotificationService notificationService,
        ILogger<RequisitionNotificationDispatcher>? logger = null,
        INotificationRoleRecipientDirectory? roleRecipientDirectory = null,
        IApprovalOrganizationDirectory? organizationDirectory = null,
        IProcessingDepartmentDirectory? processingDepartments = null,
        NotificationRecipientDirectory? recipientDirectory = null)
    {
        _organizationDirectory = organizationDirectory;
        _processingDepartments = processingDepartments;
        _recipientDirectory = recipientDirectory;
        _dispatcher = new ApprovalNotificationDispatcher(
            notificationService,
            roleRecipientDirectory,
            organizationDirectory,
            logger);
    }

    public async Task NotifyPendingApproverAsync(
        RequisitionResponse requisition, RequisitionApprovalResponse approval,
        Guid actorEmployeeId, CancellationToken cancellationToken)
    {
        var step = approval.Steps.OrderBy(step => step.SequenceOrder)
            .FirstOrDefault(step => step.Status == ApprovalStepStatus.Pending);
        if (!await IsValidApproverAsync(requisition, step?.ApproverEmployeeId, cancellationToken))
        {
            await NotifyBlockedStepAsync(requisition, approval, step?.Id, cancellationToken);
            return;
        }

        if (approval.Steps.Any(step => step.Status == ApprovalStepStatus.Approved))
            await NotifyStepCompletedAsync(requisition, approval, actorEmployeeId, cancellationToken);
        else
            await NotifySubmittedAsync(requisition, approval, Guid.Empty, cancellationToken);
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

    public async Task NotifyFullyApprovedAsync(
        RequisitionResponse requisition,
        RequisitionApprovalResponse approval,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        await _dispatcher.NotifyFullyApprovedAsync(
            CreateSubject(requisition), approval.Id, actorEmployeeId, cancellationToken);

        if (_processingDepartments is null || _recipientDirectory is null)
            return;

        if (await _processingDepartments.GetProcessingDepartmentIdAsync(cancellationToken)
            is not Guid department)
        {
            await _dispatcher.NotifyAdministratorsAsync(
                requisition.DepartmentId,
                NotificationType.ProcessingDepartmentConfigurationMissing,
                "Processing department is not configured",
                "No active processing department is configured to accept " +
                "requisitions for fulfillment.",
                $"requisition:{requisition.Id:N}:approval:{approval.Id:N}:processing-department-missing",
                cancellationToken,
                "/organization/departments");
            return;
        }

        var processors = await _recipientDirectory.GetFulfillmentAcceptorsAsync(
            department, cancellationToken);
        foreach (var employeeId in processors.Where(id => id != requisition.RequestedByEmployeeId))
        {
            await _dispatcher.NotifyCoreAsync(
                department, employeeId, Guid.Empty, NotificationType.RequisitionReadyForProcessing,
                NotificationSeverity.Standard, "Requisition ready for processing",
                $"Requisition {requisition.RequisitionNumber} is ready to accept for fulfillment.",
                $"/requisitions/{requisition.Id}/fulfillment",
                $"requisition:{requisition.Id:N}:approval:{approval.Id:N}:ready-for-processing",
                cancellationToken);
        }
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

    public async Task<bool> IsValidApproverAsync(
        RequisitionResponse requisition, Guid? approverId, CancellationToken cancellationToken)
    {
        if (approverId is not Guid employeeId || employeeId == Guid.Empty ||
            employeeId == requisition.RequestedByEmployeeId)
            return false;

        if (_organizationDirectory is not null &&
            await _organizationDirectory.GetEmployeeAsync(employeeId, cancellationToken) is not { IsActive: true })
            return false;

        return _recipientDirectory is null ||
            await _recipientDirectory.CanApproveRequisitionAsync(employeeId, cancellationToken);
    }

    public Task NotifyReturnedAsync(
        RequisitionResponse requisition, RequisitionApprovalResponse approval,
        Guid actorEmployeeId, CancellationToken cancellationToken) =>
        _dispatcher.NotifyReturnedAsync(CreateSubject(requisition), approval.Id,
            actorEmployeeId, cancellationToken);

    public async Task NotifyCancelledAsync(
        RequisitionResponse requisition, RequisitionApprovalResponse? approval,
        Guid actorEmployeeId, CancellationToken cancellationToken)
    {
        if (requisition.RequestedByEmployeeId is Guid creator)
        {
            await _dispatcher.NotifyCoreAsync(
                requisition.DepartmentId, creator, Guid.Empty, NotificationType.RequisitionCancelled,
                NotificationSeverity.Standard, "Requisition cancelled",
                $"Requisition {requisition.RequisitionNumber} was cancelled.",
                $"/requisitions/{requisition.Id}", $"requisition:{requisition.Id:N}:cancelled",
                cancellationToken);
        }

        // A returned process was already closed before the requisition was cancelled.
        if (approval is { IsCancelled: true } &&
            !approval.Steps.Any(step => step.Status == ApprovalStepStatus.Returned))
        {
            await _dispatcher.NotifyApprovalCancelledAsync(CreateSubject(requisition), approval.Id,
                MapSteps(approval).Where(step => step.ApproverEmployeeId != requisition.RequestedByEmployeeId).ToArray(),
                actorEmployeeId, cancellationToken);
        }
    }

    public Task NotifyMissingWorkflowAsync(Guid departmentId, CancellationToken cancellationToken) =>
        _dispatcher.NotifyAdministratorsAsync(departmentId, NotificationType.RequisitionApprovalWorkflowMissing,
            "Requisition approval workflow is missing",
            $"Department {departmentId} has no active requisition approval workflow.",
            $"requisition:department:{departmentId:N}:workflow-missing", cancellationToken);

    private Task NotifyBlockedStepAsync(
        RequisitionResponse requisition, RequisitionApprovalResponse approval,
        Guid? stepId, CancellationToken cancellationToken) =>
        _dispatcher.NotifyAdministratorsAsync(requisition.DepartmentId,
            NotificationType.ApprovalWorkflowNoValidApprover, "Requisition approval has no valid approver",
            $"The current approval step for requisition {requisition.RequisitionNumber} has no valid assigned approver.",
            $"requisition:{requisition.Id:N}:approval:{approval.Id:N}:blocked:{stepId:N}", cancellationToken);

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
