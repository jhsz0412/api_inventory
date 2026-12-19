using Approvals.Application.Contracts;
using Approvals.Application.DTOs.Audit;
using Approvals.Application.Interfaces;
using Approvals.Application.Security;
using Approvals.Domain.Entities;
using BuildingBlocks.Application.Security;

namespace Approvals.Application.Services;

/// <summary>
/// Read-only approval audit history. Audit records are append-only.
/// Visibility is decided here, in the application layer, so no controller or
/// integration path can bypass it.
/// </summary>
public sealed class ApprovalAuditService : IApprovalAuditService
{
    private readonly IApprovalsRepository _repository;
    private readonly IApprovalOrganizationDirectory _organizationDirectory;
    private readonly IAccessContextProvider _accessContextProvider;

    public ApprovalAuditService(
        IApprovalsRepository repository,
        IApprovalOrganizationDirectory organizationDirectory,
        IAccessContextProvider accessContextProvider)
    {
        _repository = repository;
        _organizationDirectory = organizationDirectory;
        _accessContextProvider = accessContextProvider;
    }

    public async Task<IReadOnlyCollection<ApprovalAuditLogResponse>>
        GetByRequisitionIdAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default)
    {
        if (requisitionId == Guid.Empty)
            throw new ArgumentException("Requisition ID is required.");

        // The approval carries the owning department and the step
        // assignments, which are the two facts the visibility rules need.
        var approval = await _repository.GetApprovalByRequisitionIdAsync(
            requisitionId, cancellationToken);

        if (approval is null)
            return [];

        var access = await _accessContextProvider.GetAsync(cancellationToken);

        if (!ApprovalVisibility.CanReadApproval(access, approval))
            return [];

        var logs = await _repository.GetAuditLogsByRequisitionIdAsync(
            requisitionId, cancellationToken);

        return await MapAsync(logs, cancellationToken);
    }

    public async Task<IReadOnlyCollection<ApprovalAuditLogResponse>>
        GetByWorkflowIdAsync(
            Guid workflowId,
            CancellationToken cancellationToken = default)
    {
        if (workflowId == Guid.Empty)
            throw new ArgumentException("Workflow ID is required.");

        // Workflow configuration audit is department-owned. An unknown
        // workflow returns an empty history, the same as an invisible one, so
        // the endpoint does not reveal which workflows exist.
        var workflow = await _repository.GetWorkflowByIdAsync(
            workflowId, cancellationToken);

        if (workflow is null)
            return [];

        var access = await _accessContextProvider.GetAsync(cancellationToken);

        if (!await ApprovalVisibility.CanReadWorkflowDepartmentAsync(
                access, workflow.DepartmentId, _organizationDirectory, cancellationToken))
            return [];

        var logs = await _repository.GetAuditLogsByWorkflowIdAsync(
            workflowId, cancellationToken);

        return await MapAsync(logs, cancellationToken);
    }

    /// <summary>
    /// Resolves every actor name in one batch so the audit response never
    /// shows a raw employee id and never issues one lookup per entry.
    /// </summary>
    private async Task<IReadOnlyCollection<ApprovalAuditLogResponse>> MapAsync(
        IReadOnlyCollection<ApprovalAuditLog> logs,
        CancellationToken cancellationToken)
    {
        if (logs.Count == 0)
            return [];

        var actorIds = logs
            .Select(log => log.ActorEmployeeId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();

        var employees = await _organizationDirectory.GetEmployeesAsync(
            actorIds, cancellationToken);

        var actorNames = employees.ToDictionary(
            entry => entry.Key,
            entry => entry.Value.DisplayName);

        return logs
            .Select(log => Map(log, actorNames))
            .ToList();
    }

    private static ApprovalAuditLogResponse Map(
        ApprovalAuditLog log,
        IReadOnlyDictionary<Guid, string> actorNames)
    {
        return new ApprovalAuditLogResponse
        {
            Id = log.Id,
            RequisitionApprovalId = log.RequisitionApprovalId,
            RequisitionId = log.RequisitionId,
            DepartmentId = log.DepartmentId,
            DepartmentApprovalWorkflowId = log.DepartmentApprovalWorkflowId,
            ActorEmployeeId = log.ActorEmployeeId,
            ActorEmployeeName = actorNames.GetValueOrDefault(log.ActorEmployeeId),
            Action = log.Action,
            SequenceOrder = log.SequenceOrder,
            PreviousStatus = log.PreviousStatus,
            NewStatus = log.NewStatus,
            Comments = log.Comments,
            OccurredAtUtc = log.OccurredAtUtc
        };
    }
}
