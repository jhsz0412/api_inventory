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
    private readonly IAccessContextProvider _accessContextProvider;

    public ApprovalAuditService(
        IApprovalsRepository repository,
        IAccessContextProvider accessContextProvider)
    {
        _repository = repository;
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

        return logs.Select(Map).ToList();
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

        if (!ApprovalVisibility.CanReadDepartment(access, workflow.DepartmentId))
            return [];

        var logs = await _repository.GetAuditLogsByWorkflowIdAsync(
            workflowId, cancellationToken);

        return logs.Select(Map).ToList();
    }

    private static ApprovalAuditLogResponse Map(ApprovalAuditLog log)
    {
        return new ApprovalAuditLogResponse
        {
            Id = log.Id,
            RequisitionApprovalId = log.RequisitionApprovalId,
            RequisitionId = log.RequisitionId,
            DepartmentId = log.DepartmentId,
            DepartmentApprovalWorkflowId = log.DepartmentApprovalWorkflowId,
            ActorEmployeeId = log.ActorEmployeeId,
            Action = log.Action,
            SequenceOrder = log.SequenceOrder,
            PreviousStatus = log.PreviousStatus,
            NewStatus = log.NewStatus,
            Comments = log.Comments,
            OccurredAtUtc = log.OccurredAtUtc
        };
    }
}
