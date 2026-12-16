using Approvals.Application.Contracts;
using Approvals.Application.DTOs.Approvals;
using Approvals.Application.Interfaces;
using Approvals.Application.Security;
using Approvals.Domain.Entities;
using Approvals.Domain.Enums;
using BuildingBlocks.Application.Security;

namespace Approvals.Application.Services;

/// <summary>
/// PPMP approval decisions. The mechanism mirrors requisition approvals, but
/// the business meaning is PPMP-specific: the Planning module owns the PPMP
/// state transition, and this service only records the ordered decisions.
/// </summary>
public sealed class PpmpApprovalService : IPpmpApprovalService
{
    private readonly IApprovalsRepository _repository;
    private readonly IApprovalOrganizationDirectory _organizationDirectory;
    private readonly IAccessContextProvider _accessContextProvider;

    public PpmpApprovalService(
        IApprovalsRepository repository,
        IApprovalOrganizationDirectory organizationDirectory,
        IAccessContextProvider accessContextProvider)
    {
        _repository = repository;
        _organizationDirectory = organizationDirectory;
        _accessContextProvider = accessContextProvider;
    }

    public async Task<PpmpApprovalResponse> StartAsync(
        Guid ppmpId,
        Guid departmentId,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        EnsureRequiredIds(ppmpId, departmentId, actorEmployeeId);

        var existing = await _repository.GetPpmpApprovalByPpmpIdAsync(
            ppmpId, cancellationToken);

        // Starting is idempotent: a retry after a partial failure (for example,
        // the PPMP was saved as Submitted but the approval insert failed) must
        // return the open process instead of creating a second one.
        if (existing is not null)
        {
            if (existing.IsActive)
                return await MapAsync(existing, cancellationToken);

            // A closed process stays as history. Only a cancelled process (the
            // PPMP was returned for revision) may be followed by a new one.
            if (!existing.IsCancelled)
                throw new InvalidOperationException(
                    "This PPMP already has a decided approval process.");
        }

        var workflow = await _repository.GetActiveWorkflowByDepartmentAsync(
            departmentId, ApprovalType.Ppmp, cancellationToken);

        if (workflow is null)
            throw new InvalidOperationException(
                "The department has no active PPMP approval workflow.");

        var approvers = workflow.Steps
            .OrderBy(x => x.SequenceOrder)
            .Select(x => (x.ApproverEmployeeId, x.SequenceOrder))
            .ToList();

        var approval = new PpmpApproval(ppmpId, departmentId, approvers);

        _repository.AddPpmpApproval(approval);

        _repository.AddAuditLog(new ApprovalAuditLog(
            actorEmployeeId,
            ApprovalAuditAction.ApprovalStarted,
            departmentId: departmentId,
            previousStatus: "Submitted",
            newStatus: "PendingApproval",
            departmentApprovalWorkflowId: workflow.Id,
            approvalType: ApprovalType.Ppmp,
            ppmpApprovalId: approval.Id,
            ppmpId: ppmpId));

        await _repository.SaveChangesAsync(cancellationToken);

        return await MapAsync(approval, cancellationToken);
    }

    public async Task<PpmpApprovalResponse?> GetByPpmpIdAsync(
        Guid ppmpId,
        CancellationToken cancellationToken = default)
    {
        var approval = await _repository.GetPpmpApprovalByPpmpIdAsync(
            ppmpId, cancellationToken);

        if (approval is null)
            return null;

        var access = await _accessContextProvider.GetAsync(cancellationToken);

        return ApprovalVisibility.CanReadApproval(access, approval)
            ? await MapAsync(approval, cancellationToken)
            : null;
    }

    public async Task<PpmpApprovalResponse?> GetByPpmpIdForIntegrationAsync(
        Guid ppmpId,
        CancellationToken cancellationToken = default)
    {
        var approval = await _repository.GetPpmpApprovalByPpmpIdAsync(
            ppmpId, cancellationToken);

        return approval is null
            ? null
            : await MapAsync(approval, cancellationToken);
    }

    public async Task<bool> IsAssignedApproverAsync(
        Guid ppmpId,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        if (ppmpId == Guid.Empty)
            throw new ArgumentException("PPMP ID is required.", nameof(ppmpId));

        if (employeeId == Guid.Empty)
            throw new ArgumentException(
                "Employee ID is required.", nameof(employeeId));

        var approval = await _repository.GetPpmpApprovalByPpmpIdAsync(
            ppmpId, cancellationToken);

        if (approval is null)
            return false;

        return approval.Steps.Any(step =>
            step.ApproverEmployeeId == employeeId);
    }

    public async Task<PpmpApprovalResponse> ApproveAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        ApprovalActionRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsureRequiredIds(ppmpId, actorEmployeeId);

        ArgumentNullException.ThrowIfNull(request);

        var approval = await GetRequiredApprovalAsync(
            ppmpId, cancellationToken);

        var currentStep = approval.GetCurrentStep();
        var sequenceOrder = currentStep.SequenceOrder;

        approval.ApproveCurrentStep(actorEmployeeId, request.Comments);

        _repository.AddAuditLog(new ApprovalAuditLog(
            actorEmployeeId,
            ApprovalAuditAction.StepApproved,
            departmentId: approval.DepartmentId,
            sequenceOrder: sequenceOrder,
            previousStatus: "Pending",
            newStatus: "Approved",
            comments: request.Comments,
            approvalType: ApprovalType.Ppmp,
            ppmpApprovalId: approval.Id,
            ppmpId: ppmpId));

        if (approval.IsCompleted)
        {
            _repository.AddAuditLog(new ApprovalAuditLog(
                actorEmployeeId,
                ApprovalAuditAction.ApprovalCompleted,
                departmentId: approval.DepartmentId,
                previousStatus: "PendingApproval",
                newStatus: "Approved",
                approvalType: ApprovalType.Ppmp,
                ppmpApprovalId: approval.Id,
                ppmpId: ppmpId));
        }

        await _repository.SaveChangesAsync(cancellationToken);

        return await MapAsync(approval, cancellationToken);
    }

    public async Task<PpmpApprovalResponse> RejectAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        ApprovalActionRequest request,
        CancellationToken cancellationToken = default)
    {
        EnsureRequiredIds(ppmpId, actorEmployeeId);

        ArgumentNullException.ThrowIfNull(request);

        var approval = await GetRequiredApprovalAsync(
            ppmpId, cancellationToken);

        var currentStep = approval.GetCurrentStep();
        var sequenceOrder = currentStep.SequenceOrder;

        approval.RejectCurrentStep(actorEmployeeId, request.Comments);

        _repository.AddAuditLog(new ApprovalAuditLog(
            actorEmployeeId,
            ApprovalAuditAction.StepRejected,
            departmentId: approval.DepartmentId,
            sequenceOrder: sequenceOrder,
            previousStatus: "Pending",
            newStatus: "Rejected",
            comments: request.Comments,
            approvalType: ApprovalType.Ppmp,
            ppmpApprovalId: approval.Id,
            ppmpId: ppmpId));

        _repository.AddAuditLog(new ApprovalAuditLog(
            actorEmployeeId,
            ApprovalAuditAction.ApprovalRejected,
            departmentId: approval.DepartmentId,
            previousStatus: "PendingApproval",
            newStatus: "Rejected",
            comments: request.Comments,
            approvalType: ApprovalType.Ppmp,
            ppmpApprovalId: approval.Id,
            ppmpId: ppmpId));

        await _repository.SaveChangesAsync(cancellationToken);

        return await MapAsync(approval, cancellationToken);
    }

    public async Task<PpmpApprovalResponse?> CancelActiveAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        string? comments = null,
        CancellationToken cancellationToken = default)
    {
        EnsureRequiredIds(ppmpId, actorEmployeeId);

        var approval = await _repository.GetPpmpApprovalByPpmpIdAsync(
            ppmpId, cancellationToken);

        if (approval is null)
            return null;

        // Already closed: a retry after a partial failure must not write a
        // second cancellation entry.
        if (!approval.Cancel())
            return await MapAsync(approval, cancellationToken);

        _repository.AddAuditLog(new ApprovalAuditLog(
            actorEmployeeId,
            ApprovalAuditAction.ApprovalCancelled,
            departmentId: approval.DepartmentId,
            previousStatus: "PendingApproval",
            newStatus: "Cancelled",
            comments: comments,
            approvalType: ApprovalType.Ppmp,
            ppmpApprovalId: approval.Id,
            ppmpId: ppmpId));

        await _repository.SaveChangesAsync(cancellationToken);

        return await MapAsync(approval, cancellationToken);
    }

    private async Task<PpmpApproval> GetRequiredApprovalAsync(
        Guid ppmpId,
        CancellationToken cancellationToken)
    {
        return await _repository.GetPpmpApprovalByPpmpIdAsync(
            ppmpId, cancellationToken)
            ?? throw new KeyNotFoundException(
                "Approval has not been started for this PPMP.");
    }

    private static void EnsureRequiredIds(params Guid[] ids)
    {
        if (ids.Any(id => id == Guid.Empty))
            throw new ArgumentException("Required IDs cannot be empty.");
    }

    private async Task<PpmpApprovalResponse> MapAsync(
        PpmpApproval approval,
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

    private static PpmpApprovalResponse Map(
        PpmpApproval approval,
        IReadOnlyDictionary<Guid, string> approverNames)
    {
        var currentApprover = approval.IsActive
            ? approval.Steps
                .Where(x => x.Status == ApprovalStepStatus.Pending)
                .OrderBy(x => x.SequenceOrder)
                .Select(x => (Guid?)x.ApproverEmployeeId)
                .FirstOrDefault()
            : null;

        return new PpmpApprovalResponse
        {
            Id = approval.Id,
            PpmpId = approval.PpmpId,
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
                .Select(x => new PpmpApprovalStepResponse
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
