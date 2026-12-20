using Approvals.Application.Contracts;
using Approvals.Application.DTOs.Approvals;
using Approvals.Application.Interfaces;
using Approvals.Application.Security;
using Approvals.Domain.Entities;
using Approvals.Domain.Enums;
using BuildingBlocks.Application.Security;

namespace Approvals.Application.Services;

public sealed class RequisitionApprovalService
    : IRequisitionApprovalService
{
    private readonly IApprovalsRepository _repository;
    private readonly IApprovalOrganizationDirectory _organizationDirectory;
    private readonly IAccessContextProvider _accessContextProvider;

    public RequisitionApprovalService(
        IApprovalsRepository repository,
        IApprovalOrganizationDirectory organizationDirectory,
        IAccessContextProvider accessContextProvider)
    {
        _repository = repository;
        _organizationDirectory = organizationDirectory;
        _accessContextProvider = accessContextProvider;
    }

    public async Task<RequisitionApprovalResponse> StartAsync(
        Guid requisitionId,
        Guid departmentId,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        EnsureRequiredIds(requisitionId, departmentId, actorEmployeeId);

        var existing = await _repository.GetApprovalByRequisitionIdAsync(
            requisitionId, cancellationToken);

        // Starting is idempotent: a retry after a partial failure (for example,
        // the requisition was saved as Submitted but the approval insert failed)
        // must return the existing process instead of creating a second one.
        if (existing is { IsCancelled: false })
            return await MapAsync(existing, cancellationToken);

        var workflow = await _repository.GetActiveWorkflowByDepartmentAsync(
            departmentId, ApprovalType.Requisition, cancellationToken);

        if (workflow is null)
            throw new InvalidOperationException(
                "The department has no active approval workflow.");

        var approvers = workflow.Steps
            .OrderBy(x => x.SequenceOrder)
            .Select(x => (x.ApproverEmployeeId, x.SequenceOrder))
            .ToList();

        var approval = new RequisitionApproval(
            requisitionId, departmentId, approvers);

        _repository.AddApproval(approval);

        _repository.AddAuditLog(new ApprovalAuditLog(
            actorEmployeeId,
            ApprovalAuditAction.ApprovalStarted,
            requisitionApprovalId: approval.Id,
            requisitionId: requisitionId,
            departmentId: departmentId,
            previousStatus: "Submitted",
            newStatus: "PendingApproval",
            departmentApprovalWorkflowId: workflow.Id));

        await _repository.SaveChangesAsync(cancellationToken);

        return await MapAsync(approval, cancellationToken);
    }

    /// <summary>
    /// Caller-facing read of an approval process. The caller must be able to
    /// see the requisition's department, hold global read, or be assigned to a
    /// step of this approval. An invisible approval returns
    /// <see langword="null"/> so the controller can answer not found instead
    /// of revealing that the approval exists.
    /// </summary>
    public async Task<RequisitionApprovalResponse?> GetByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var approval = await _repository.GetApprovalByRequisitionIdAsync(
            requisitionId, cancellationToken);

        if (approval is null)
            return null;

        var access = await _accessContextProvider.GetAsync(cancellationToken);

        return ApprovalVisibility.CanReadApproval(access, approval)
            ? await MapAsync(approval, cancellationToken)
            : null;
    }

    /// <summary>
    /// Trusted cross-module read used by the requisition approval coordinator.
    /// The coordinator applies the approval workflow authorization rules. This
    /// method must never be exposed through a caller-facing HTTP endpoint.
    /// </summary>
    public async Task<RequisitionApprovalResponse?> GetByRequisitionIdForIntegrationAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var approval = await _repository.GetApprovalByRequisitionIdAsync(
            requisitionId, cancellationToken);

        return approval is null
            ? null
            : await MapAsync(approval, cancellationToken);
    }

    /// <summary>
    /// Trusted cross-module read used to enrich requisition responses. The
    /// caller has already applied its own departmental visibility to the
    /// requisition list, and this method must never be exposed through a
    /// caller-facing HTTP endpoint.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, RequisitionApprovalResponse>>
        GetByRequisitionIdsAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default)
    {
        var approvals = await _repository.GetApprovalsByRequisitionIdsAsync(
            requisitionIds, cancellationToken);

        if (approvals.Count == 0)
            return new Dictionary<Guid, RequisitionApprovalResponse>();

        // One lookup for the whole page instead of one per approval.
        var approverIds = approvals
            .SelectMany(approval =>
                approval.Steps.Select(step => step.ApproverEmployeeId))
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();

        var employees = await _organizationDirectory.GetEmployeesAsync(
            approverIds, cancellationToken);

        var approverNames = employees.ToDictionary(
            entry => entry.Key,
            entry => entry.Value.DisplayName);

        return approvals.ToDictionary(
            approval => approval.RequisitionId,
            approval => Map(approval, approverNames));
    }

    public async Task<bool> IsAssignedApproverAsync(
        Guid requisitionId,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        if (requisitionId == Guid.Empty)
            throw new ArgumentException("Requisition ID is required.", nameof(requisitionId));

        if (employeeId == Guid.Empty)
            throw new ArgumentException("Employee ID is required.", nameof(employeeId));

        var approval = await _repository.GetApprovalByRequisitionIdAsync(
            requisitionId, cancellationToken);

        if (approval is null)
            return false;

        return approval.Steps.Any(step =>
            step.ApproverEmployeeId == employeeId);
    }

    public async Task<RequisitionApprovalResponse> ApproveAsync(
        Guid requisitionId,
        Guid actorEmployeeId,
        ApprovalActionRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsureRequiredIds(requisitionId, actorEmployeeId);

        ArgumentNullException.ThrowIfNull(request);

        var approval = await GetRequiredApprovalAsync(
            requisitionId, cancellationToken);

        var currentStep = approval.GetCurrentStep();
        var sequenceOrder = currentStep.SequenceOrder;

        approval.ApproveCurrentStep(actorEmployeeId, request.Comments);

        _repository.AddAuditLog(new ApprovalAuditLog(
            actorEmployeeId,
            ApprovalAuditAction.StepApproved,
            requisitionApprovalId: approval.Id,
            requisitionId: requisitionId,
            departmentId: approval.DepartmentId,
            sequenceOrder: sequenceOrder,
            previousStatus: "Pending",
            newStatus: "Approved",
            comments: request.Comments));

        if (approval.IsCompleted)
        {
            _repository.AddAuditLog(new ApprovalAuditLog(
                actorEmployeeId,
                ApprovalAuditAction.ApprovalCompleted,
                requisitionApprovalId: approval.Id,
                requisitionId: requisitionId,
                departmentId: approval.DepartmentId,
                previousStatus: "PendingApproval",
                newStatus: "Approved"));
        }

        await _repository.SaveChangesAsync(cancellationToken);

        return await MapAsync(approval, cancellationToken);
    }

    public async Task<RequisitionApprovalResponse> RejectAsync(
        Guid requisitionId,
        Guid actorEmployeeId,
        ApprovalActionRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsureRequiredIds(requisitionId, actorEmployeeId);

        ArgumentNullException.ThrowIfNull(request);

        var approval = await GetRequiredApprovalAsync(
            requisitionId, cancellationToken);

        var currentStep = approval.GetCurrentStep();
        var sequenceOrder = currentStep.SequenceOrder;

        approval.RejectCurrentStep(actorEmployeeId, request.Comments);

        _repository.AddAuditLog(new ApprovalAuditLog(
            actorEmployeeId,
            ApprovalAuditAction.StepRejected,
            requisitionApprovalId: approval.Id,
            requisitionId: requisitionId,
            departmentId: approval.DepartmentId,
            sequenceOrder: sequenceOrder,
            previousStatus: "Pending",
            newStatus: "Rejected",
            comments: request.Comments));

        _repository.AddAuditLog(new ApprovalAuditLog(
            actorEmployeeId,
            ApprovalAuditAction.ApprovalRejected,
            requisitionApprovalId: approval.Id,
            requisitionId: requisitionId,
            departmentId: approval.DepartmentId,
            previousStatus: "PendingApproval",
            newStatus: "Rejected",
            comments: request.Comments));

        await _repository.SaveChangesAsync(cancellationToken);

        return await MapAsync(approval, cancellationToken);
    }

    public async Task<RequisitionApprovalResponse> ReturnAsync(
        Guid requisitionId, Guid actorEmployeeId, ApprovalActionRequest request,
        CancellationToken cancellationToken = default)
    {
        var approval = await GetRequiredApprovalAsync(requisitionId, cancellationToken);
        var sequenceOrder = approval.GetCurrentStep().SequenceOrder;
        approval.ReturnCurrentStep(actorEmployeeId, request.Comments ?? string.Empty);

        _repository.AddAuditLog(new ApprovalAuditLog(
            actorEmployeeId, ApprovalAuditAction.ApprovalReturned,
            requisitionApprovalId: approval.Id, requisitionId: requisitionId,
            departmentId: approval.DepartmentId, sequenceOrder: sequenceOrder,
            previousStatus: "PendingApproval", newStatus: "Returned",
            comments: request.Comments));

        await _repository.SaveChangesAsync(cancellationToken);
        return await MapAsync(approval, cancellationToken);
    }

    public async Task<RequisitionApprovalResponse> CancelAsync(
        Guid requisitionId, Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        var approval = await GetRequiredApprovalAsync(requisitionId, cancellationToken);
        approval.Cancel();

        _repository.AddAuditLog(new ApprovalAuditLog(
            actorEmployeeId, ApprovalAuditAction.ApprovalCancelled,
            requisitionApprovalId: approval.Id, requisitionId: requisitionId,
            departmentId: approval.DepartmentId,
            previousStatus: "PendingApproval", newStatus: "Cancelled"));

        await _repository.SaveChangesAsync(cancellationToken);
        return await MapAsync(approval, cancellationToken);
    }

    private async Task<RequisitionApproval> GetRequiredApprovalAsync(
        Guid requisitionId,
        CancellationToken cancellationToken)
    {
        return await _repository.GetApprovalByRequisitionIdAsync(
            requisitionId, cancellationToken)
            ?? throw new KeyNotFoundException(
                "Approval has not been started for this requisition.");
    }

    private static void EnsureRequiredIds(params Guid[] ids)
    {
        if (ids.Any(id => id == Guid.Empty))
            throw new ArgumentException("Required IDs cannot be empty.");
    }

    /// <summary>
    /// Resolves the approver names for one approval before mapping it, so the
    /// response never exposes a raw employee id. Names are optional data: a
    /// removed employee renders as an empty cell rather than failing the read.
    /// </summary>
    private async Task<RequisitionApprovalResponse> MapAsync(
        RequisitionApproval approval,
        CancellationToken cancellationToken)
    {
        var approverIds = approval.Steps
            .Select(step => step.ApproverEmployeeId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();

        var employees = await _organizationDirectory.GetEmployeesAsync(
            approverIds, cancellationToken);

        var approverNames = employees.ToDictionary(
            entry => entry.Key,
            entry => entry.Value.DisplayName);

        return Map(approval, approverNames);
    }

    private static RequisitionApprovalResponse Map(
        RequisitionApproval approval,
        IReadOnlyDictionary<Guid, string> approverNames)
    {
        var currentApprover = approval.IsActive
            ? approval.Steps
                .Where(x => x.Status == ApprovalStepStatus.Pending)
                .OrderBy(x => x.SequenceOrder)
                .Select(x => (Guid?)x.ApproverEmployeeId)
                .FirstOrDefault()
            : null;

        return new RequisitionApprovalResponse
        {
            Id = approval.Id,
            RequisitionId = approval.RequisitionId,
            DepartmentId = approval.DepartmentId,
            IsCompleted = approval.IsCompleted,
            IsRejected = approval.IsRejected,
            IsCancelled = approval.IsCancelled,
            StartedAtUtc = approval.StartedAtUtc,
            CompletedAtUtc = approval.CompletedAtUtc,
            CurrentApproverEmployeeId = currentApprover,
            CurrentApproverEmployeeName = currentApprover is Guid currentApproverId
                ? approverNames.GetValueOrDefault(currentApproverId)
                : null,
            Steps = approval.Steps
                .OrderBy(x => x.SequenceOrder)
                .Select(x => new RequisitionApprovalStepResponse
                {
                    Id = x.Id,
                    ApproverEmployeeId = x.ApproverEmployeeId,
                    ApproverEmployeeName =
                        approverNames.GetValueOrDefault(x.ApproverEmployeeId),
                    SequenceOrder = x.SequenceOrder,
                    Status = x.Status,
                    ActedAtUtc = x.ActedAtUtc,
                    Comments = x.Comments
                })
                .ToList()
        };
    }
}