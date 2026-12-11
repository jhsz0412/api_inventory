using Approvals.Application.DTOs.Audit;
using Approvals.Application.Interfaces;
using Approvals.Domain.Entities;

namespace Approvals.Application.Services;

public sealed class ApprovalAuditService : IApprovalAuditService
{
    private readonly IApprovalsRepository _repository;

    public ApprovalAuditService(IApprovalsRepository repository)
    {
        _repository = repository;
    }

    public async Task<IReadOnlyCollection<ApprovalAuditLogResponse>>
        GetByRequisitionIdAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default)
    {
        if (requisitionId == Guid.Empty)
            throw new ArgumentException("Requisition ID is required.");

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
