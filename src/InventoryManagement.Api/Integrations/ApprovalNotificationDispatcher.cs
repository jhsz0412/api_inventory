using Approvals.Application.Contracts;
using Approvals.Application.DTOs.Workflows;
using Approvals.Domain.Enums;
using Notifications.Application.Contracts;
using Notifications.Application.DTOs;
using Notifications.Domain.Enums;

namespace InventoryManagement.Api.Integrations;

public enum ApprovalNotificationEntityKind
{
    Ppmp = 1,
    Requisition = 2
}

/// <summary>
/// The business record an approval process belongs to. The dispatcher uses
/// this instead of module-specific DTOs so PPMP and Requisition approvals follow
/// exactly the same recipient, route, severity and deduplication rules.
/// </summary>
public sealed record ApprovalNotificationSubject(
    ApprovalNotificationEntityKind Kind,
    Guid EntityId,
    Guid DepartmentId,
    Guid? CreatorEmployeeId,
    string ReferenceNumber);

/// <summary>
/// Minimal approval step view needed to resolve the current or next pending
/// assigned approver.
/// </summary>
public sealed record ApprovalNotificationStep(
    Guid ApproverEmployeeId,
    int SequenceOrder,
    ApprovalStepStatus Status);

/// <summary>
/// Translates approval workflow transitions into targeted in-app
/// notifications for PPMP and Requisition approvals.
///
/// Every notification goes to a specific assigned approver, the process
/// creator, or the active System Administrator role holders. Nothing is ever
/// sent to an entire department. Deduplication keys are derived from the
/// business entity, approval process, step and event so retries are idempotent.
/// </summary>
public sealed class ApprovalNotificationDispatcher
{
    public const string SystemAdministratorRoleName = "System Administrator";
    public const string ApprovalWorkflowsRoute = "/approvals/workflows";

    private readonly INotificationService _notificationService;
    private readonly INotificationRoleRecipientDirectory? _roleRecipientDirectory;
    private readonly IApprovalOrganizationDirectory? _organizationDirectory;
    private readonly ILogger? _logger;

    public ApprovalNotificationDispatcher(
        INotificationService notificationService,
        INotificationRoleRecipientDirectory? roleRecipientDirectory = null,
        IApprovalOrganizationDirectory? organizationDirectory = null,
        ILogger? logger = null)
    {
        _notificationService = notificationService;
        _roleRecipientDirectory = roleRecipientDirectory;
        _organizationDirectory = organizationDirectory;
        _logger = logger;
    }

    public Task NotifySubmittedAsync(
        ApprovalNotificationSubject subject,
        Guid approvalId,
        IReadOnlyCollection<ApprovalNotificationStep> steps,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        var step = GetCurrentPendingStep(steps);

        if (step is null)
            return Task.CompletedTask;

        var metadata = GetMetadata(subject.Kind);

        return NotifyAsync(
            subject.DepartmentId,
            step.ApproverEmployeeId,
            actorEmployeeId,
            metadata.SubmittedType,
            NotificationSeverity.Critical,
            metadata.SubmittedTitle,
            $"{metadata.Label} {subject.ReferenceNumber} was submitted and is awaiting your approval.",
            BuildRoute(subject),
            BuildApprovalKey(
                subject,
                approvalId,
                $"submitted:step:{step.SequenceOrder}"),
            cancellationToken);
    }

    public Task NotifyStepCompletedAsync(
        ApprovalNotificationSubject subject,
        Guid approvalId,
        IReadOnlyCollection<ApprovalNotificationStep> steps,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        var nextStep = GetCurrentPendingStep(steps);

        if (nextStep is null)
            return Task.CompletedTask;

        var completedSequence = steps
            .Where(step => step.Status == ApprovalStepStatus.Approved)
            .Select(step => step.SequenceOrder)
            .DefaultIfEmpty(0)
            .Max();

        var metadata = GetMetadata(subject.Kind);

        return NotifyAsync(
            subject.DepartmentId,
            nextStep.ApproverEmployeeId,
            actorEmployeeId,
            metadata.StepCompletedType,
            NotificationSeverity.Critical,
            metadata.StepCompletedTitle,
            $"{metadata.Label} {subject.ReferenceNumber} is now awaiting your approval.",
            BuildRoute(subject),
            BuildApprovalKey(
                subject,
                approvalId,
                $"step:{completedSequence}:next:{nextStep.SequenceOrder}"),
            cancellationToken);
    }

    public Task NotifyFullyApprovedAsync(
        ApprovalNotificationSubject subject,
        Guid approvalId,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        var metadata = GetMetadata(subject.Kind);

        return NotifyCreatorAsync(
            subject,
            actorEmployeeId,
            metadata.FullyApprovedType,
            NotificationSeverity.Standard,
            metadata.FullyApprovedTitle,
            $"{metadata.Label} {subject.ReferenceNumber} has been fully approved.",
            BuildApprovalKey(subject, approvalId, "fully-approved"),
            cancellationToken);
    }

    public Task NotifyRejectedAsync(
        ApprovalNotificationSubject subject,
        Guid approvalId,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        var metadata = GetMetadata(subject.Kind);

        return NotifyCreatorAsync(
            subject,
            actorEmployeeId,
            metadata.RejectedType,
            NotificationSeverity.Critical,
            metadata.RejectedTitle,
            $"{metadata.Label} {subject.ReferenceNumber} was rejected.",
            BuildApprovalKey(subject, approvalId, "rejected"),
            cancellationToken);
    }

    public Task NotifyReturnedAsync(
        ApprovalNotificationSubject subject,
        Guid? approvalId,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        var metadata = GetMetadata(subject.Kind);

        if (metadata.ReturnedType is not NotificationType returnedType ||
            metadata.ReturnedTitle is null)
        {
            // Returning for revision is only supported by the PPMP workflow.
            return Task.CompletedTask;
        }

        var approvalKey = approvalId?.ToString("N") ?? "none";

        return NotifyCreatorAsync(
            subject,
            actorEmployeeId,
            returnedType,
            NotificationSeverity.Critical,
            metadata.ReturnedTitle,
            $"{metadata.Label} {subject.ReferenceNumber} was returned for revision.",
            BuildApprovalKeyRaw(subject, approvalKey, "returned"),
            cancellationToken);
    }

    /// <summary>
    /// Silent audit notifications for the approvers whose pending step was
    /// closed because the approval process left the workflow.
    /// </summary>
    public async Task NotifyApprovalCancelledAsync(
        ApprovalNotificationSubject subject,
        Guid approvalId,
        IReadOnlyCollection<ApprovalNotificationStep> steps,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        var metadata = GetMetadata(subject.Kind);

        if (metadata.CancelledType is not NotificationType cancelledType ||
            metadata.CancelledTitle is null)
            return;

        var pendingSteps = steps
            .Where(step => step.Status == ApprovalStepStatus.Pending)
            .OrderBy(step => step.SequenceOrder)
            .ToArray();

        foreach (var step in pendingSteps)
        {
            await NotifyAsync(
                subject.DepartmentId,
                step.ApproverEmployeeId,
                actorEmployeeId,
                cancelledType,
                NotificationSeverity.Audit,
                metadata.CancelledTitle,
                $"The approval for {metadata.Label} {subject.ReferenceNumber} was cancelled.",
                BuildRoute(subject),
                BuildApprovalKey(
                    subject,
                    approvalId,
                    $"cancelled:step:{step.SequenceOrder}"),
                cancellationToken);
        }
    }

    public async Task<bool> HasValidApproverAsync(
        ApprovalWorkflowResponse workflow,
        CancellationToken cancellationToken = default)
    {
        var approverIds = workflow.Steps
            .Select(step => step.ApproverEmployeeId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();

        if (approverIds.Length == 0)
            return false;

        if (_organizationDirectory is null)
        {
            // Without an organization lookup, a configured step is the best
            // available evidence that the workflow has an assigned approver.
            return true;
        }

        var employees = await _organizationDirectory.GetEmployeesAsync(
            approverIds, cancellationToken);

        return approverIds.Any(id =>
            employees.TryGetValue(id, out var employee) &&
            employee.IsActive);
    }

    public async Task NotifyNoValidApproverAsync(
        ApprovalWorkflowResponse workflow,
        ApprovalNotificationEntityKind kind,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        if (_roleRecipientDirectory is null)
        {
            _logger?.LogWarning(
                "Cannot notify System Administrators about approval workflow {WorkflowId}: no role recipient directory is configured.",
                workflow.Id);
            return;
        }

        IReadOnlyList<Guid> administratorEmployeeIds;

        try
        {
            administratorEmployeeIds = await _roleRecipientDirectory
                .GetActiveEmployeeIdsByRoleNameAsync(
                    SystemAdministratorRoleName,
                    cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger?.LogWarning(
                exception,
                "Failed to resolve System Administrator recipients for approval workflow {WorkflowId}.",
                workflow.Id);
            return;
        }

        if (administratorEmployeeIds.Count == 0)
        {
            _logger?.LogWarning(
                "No active System Administrator employee was found to notify about approval workflow {WorkflowId}.",
                workflow.Id);
            return;
        }

        var label = kind == ApprovalNotificationEntityKind.Ppmp
            ? "PPMP"
            : "Requisition";
        var detail = string.IsNullOrWhiteSpace(reason)
            ? string.Empty
            : $" {reason.Trim()}";
        var message =
            $"The active {label} approval workflow '{workflow.Name}' for " +
            $"department {workflow.DepartmentId} has no valid assigned approver.{detail}";
        var deduplicationKey =
            $"approval-workflow:{workflow.Id:N}:no-valid-approver";

        foreach (var administratorEmployeeId in administratorEmployeeIds)
        {
            await NotifyCoreAsync(
                workflow.DepartmentId,
                administratorEmployeeId,
                Guid.Empty,
                NotificationType.ApprovalWorkflowNoValidApprover,
                NotificationSeverity.Critical,
                "Approval workflow has no valid approver",
                message,
                ApprovalWorkflowsRoute,
                deduplicationKey,
                cancellationToken);
        }
    }

    private Task NotifyCreatorAsync(
        ApprovalNotificationSubject subject,
        Guid actorEmployeeId,
        NotificationType type,
        NotificationSeverity severity,
        string title,
        string message,
        string deduplicationKey,
        CancellationToken cancellationToken)
    {
        if (subject.CreatorEmployeeId is not Guid creatorEmployeeId ||
            creatorEmployeeId == Guid.Empty)
        {
            return Task.CompletedTask;
        }

        return NotifyAsync(
            subject.DepartmentId,
            creatorEmployeeId,
            actorEmployeeId,
            type,
            severity,
            title,
            message,
            BuildRoute(subject),
            deduplicationKey,
            cancellationToken);
    }

    private Task NotifyAsync(
        Guid departmentId,
        Guid recipientEmployeeId,
        Guid actorEmployeeId,
        NotificationType type,
        NotificationSeverity severity,
        string title,
        string message,
        string? route,
        string deduplicationKey,
        CancellationToken cancellationToken)
    {
        if (recipientEmployeeId == Guid.Empty ||
            recipientEmployeeId == actorEmployeeId)
        {
            // Never notify the person who performed the action.
            return Task.CompletedTask;
        }

        return NotifyCoreAsync(
            departmentId,
            recipientEmployeeId,
            actorEmployeeId,
            type,
            severity,
            title,
            message,
            route,
            deduplicationKey,
            cancellationToken);
    }

    private async Task NotifyCoreAsync(
        Guid departmentId,
        Guid recipientEmployeeId,
        Guid actorEmployeeId,
        NotificationType type,
        NotificationSeverity severity,
        string title,
        string message,
        string? route,
        string deduplicationKey,
        CancellationToken cancellationToken)
    {
        if (recipientEmployeeId == Guid.Empty ||
            recipientEmployeeId == actorEmployeeId)
            return;

        try
        {
            await _notificationService.CreateAsync(
                new NotificationMessage(
                    recipientEmployeeId,
                    departmentId == Guid.Empty ? null : departmentId,
                    type,
                    severity,
                    title,
                    message,
                    route,
                    deduplicationKey),
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // The approval transition has already been saved by its own module.
            // Notification delivery must not turn a successful decision into an
            // error; the idempotent coordinator path can retry it safely.
            _logger?.LogWarning(
                exception,
                "Failed to create {NotificationType} notification for employee {EmployeeId}.",
                type,
                recipientEmployeeId);
        }
    }

    private static ApprovalNotificationStep? GetCurrentPendingStep(
        IReadOnlyCollection<ApprovalNotificationStep> steps)
    {
        return steps
            .Where(step => step.Status == ApprovalStepStatus.Pending)
            .OrderBy(step => step.SequenceOrder)
            .FirstOrDefault();
    }

    private static string BuildRoute(ApprovalNotificationSubject subject)
    {
        var prefix = subject.Kind == ApprovalNotificationEntityKind.Ppmp
            ? "/planning/ppmps"
            : "/requisitions";

        return $"{prefix}/{subject.EntityId}";
    }

    private static string BuildApprovalKey(
        ApprovalNotificationSubject subject,
        Guid approvalId,
        string suffix)
    {
        return BuildApprovalKeyRaw(
            subject,
            approvalId.ToString("N"),
            suffix);
    }

    private static string BuildApprovalKeyRaw(
        ApprovalNotificationSubject subject,
        string approvalKey,
        string suffix)
    {
        var metadata = GetMetadata(subject.Kind);

        return $"{metadata.KeyPrefix}:{subject.EntityId:N}:approval:{approvalKey}:{suffix}";
    }

    private static EntityMetadata GetMetadata(
        ApprovalNotificationEntityKind kind) => kind switch
    {
        ApprovalNotificationEntityKind.Ppmp => new EntityMetadata(
            Label: "PPMP",
            KeyPrefix: "ppmp",
            SubmittedType: NotificationType.PpmpSubmitted,
            StepCompletedType: NotificationType.PpmpStepCompleted,
            FullyApprovedType: NotificationType.PpmpFullyApproved,
            RejectedType: NotificationType.PpmpRejected,
            ReturnedType: NotificationType.PpmpReturned,
            CancelledType: NotificationType.PpmpCancelled,
            SubmittedTitle: "PPMP submitted for approval",
            StepCompletedTitle: "PPMP approval step completed",
            FullyApprovedTitle: "PPMP fully approved",
            RejectedTitle: "PPMP rejected",
            ReturnedTitle: "PPMP returned for revision",
            CancelledTitle: "PPMP approval cancelled"),
        ApprovalNotificationEntityKind.Requisition => new EntityMetadata(
            Label: "Requisition",
            KeyPrefix: "requisition",
            SubmittedType: NotificationType.RequisitionSubmitted,
            StepCompletedType: NotificationType.RequisitionStepCompleted,
            FullyApprovedType: NotificationType.RequisitionFullyApproved,
            RejectedType: NotificationType.RequisitionRejected,
            ReturnedType: null,
            CancelledType: null,
            SubmittedTitle: "Requisition submitted for approval",
            StepCompletedTitle: "Requisition approval step completed",
            FullyApprovedTitle: "Requisition fully approved",
            RejectedTitle: "Requisition rejected",
            ReturnedTitle: null,
            CancelledTitle: null),
        _ => throw new ArgumentOutOfRangeException(
            nameof(kind), kind, "Unknown approval notification entity type.")
    };

    private sealed record EntityMetadata(
        string Label,
        string KeyPrefix,
        NotificationType SubmittedType,
        NotificationType StepCompletedType,
        NotificationType FullyApprovedType,
        NotificationType RejectedType,
        NotificationType? ReturnedType,
        NotificationType? CancelledType,
        string SubmittedTitle,
        string StepCompletedTitle,
        string FullyApprovedTitle,
        string RejectedTitle,
        string? ReturnedTitle,
        string? CancelledTitle);
}
