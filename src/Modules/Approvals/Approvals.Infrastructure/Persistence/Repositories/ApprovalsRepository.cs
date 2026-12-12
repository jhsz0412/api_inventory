using Approvals.Application.DTOs.Approvals;
using Approvals.Application.Exceptions;
using Approvals.Application.Interfaces;
using Approvals.Domain.Entities;
using Approvals.Domain.Enums;
using Approvals.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Approvals.Infrastructure.Persistence.Repositories;

public sealed class ApprovalsRepository : IApprovalsRepository
{
    private readonly ApprovalsDbContext _context;

    public ApprovalsRepository(ApprovalsDbContext context)
    {
        _context = context;
    }

    public async Task<DepartmentApprovalWorkflow?> GetWorkflowByIdAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default)
    {
        return await _context.DepartmentApprovalWorkflows
            .Include(x => x.Steps)
            .FirstOrDefaultAsync(
                x => x.Id == workflowId,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<DepartmentApprovalWorkflow>>
        GetWorkflowsByDepartmentAsync(
            Guid departmentId,
            CancellationToken cancellationToken = default)
    {
        return await _context.DepartmentApprovalWorkflows
            .Include(x => x.Steps)
            .Where(x => x.DepartmentId == departmentId)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<DepartmentApprovalWorkflow?>
        GetActiveWorkflowByDepartmentAsync(
            Guid departmentId,
            CancellationToken cancellationToken = default)
    {
        // Order deterministically so that, even if more than one active
        // workflow exists because of bad data, the same one is always chosen.
        return await _context.DepartmentApprovalWorkflows
            .Include(x => x.Steps)
            .Where(x => x.DepartmentId == departmentId && x.IsActive)
            .OrderBy(x => x.CreatedAtUtc)
            .ThenBy(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<RequisitionApproval?> GetApprovalByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        return await _context.RequisitionApprovals
            .Include(x => x.Steps)
            .FirstOrDefaultAsync(
                x => x.RequisitionId == requisitionId,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<RequisitionApproval>>
        GetApprovalsByRequisitionIdsAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default)
    {
        if (requisitionIds.Count == 0)
            return [];

        var ids = requisitionIds.Distinct().ToArray();

        return await _context.RequisitionApprovals
            .Include(x => x.Steps)
            .Where(x => ids.Contains(x.RequisitionId))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<ApprovalAuditLog>>
        GetAuditLogsByRequisitionIdAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default)
    {
        return await _context.ApprovalAuditLogs
            .Where(x => x.RequisitionId == requisitionId)
            .OrderBy(x => x.OccurredAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<ApprovalAuditLog>>
        GetAuditLogsByWorkflowIdAsync(
            Guid workflowId,
            CancellationToken cancellationToken = default)
    {
        return await _context.ApprovalAuditLogs
            .Where(x => x.DepartmentApprovalWorkflowId == workflowId)
            .OrderBy(x => x.OccurredAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<PendingApprovalStepPage>
        GetPendingApprovalStepsByApproverAsync(
            Guid approverEmployeeId,
            Guid? departmentId,
            int skip,
            int take,
            CancellationToken cancellationToken = default)
    {
        var query =
            from step in _context.RequisitionApprovalSteps.AsNoTracking()
            join approval in _context.RequisitionApprovals.AsNoTracking()
                on step.RequisitionApprovalId equals approval.Id
            where step.ApproverEmployeeId == approverEmployeeId
                  && step.Status == ApprovalStepStatus.Pending
                  && !approval.IsCompleted
                  && !approval.IsRejected
                  && (!departmentId.HasValue
                      || approval.DepartmentId == departmentId.Value)
                  // Only the earliest pending step is the current step. Later
                  // pending steps are waiting for their turn.
                  && !_context.RequisitionApprovalSteps.Any(earlier =>
                      earlier.RequisitionApprovalId == step.RequisitionApprovalId
                      && earlier.Status == ApprovalStepStatus.Pending
                      && earlier.SequenceOrder < step.SequenceOrder)
            // Order before projecting: the projection contains a correlated
            // subquery, so ordering by a property of the projected record
            // cannot be translated by the relational provider.
            orderby approval.StartedAtUtc, approval.Id
            select new PendingApprovalStepData(
                approval.Id,
                approval.RequisitionId,
                approval.DepartmentId,
                step.Id,
                step.ApproverEmployeeId,
                step.SequenceOrder,
                _context.RequisitionApprovalSteps.Count(other =>
                    other.RequisitionApprovalId == approval.Id),
                approval.IsCompleted,
                approval.IsRejected,
                approval.StartedAtUtc);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return new PendingApprovalStepPage(items, totalCount);
    }

    public void AddWorkflow(DepartmentApprovalWorkflow workflow)
    {
        _context.DepartmentApprovalWorkflows.Add(workflow);
    }

    public void AddApproval(RequisitionApproval approval)
    {
        _context.RequisitionApprovals.Add(approval);
    }

    public void AddAuditLog(ApprovalAuditLog auditLog)
    {
        _context.ApprovalAuditLogs.Add(auditLog);
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ApprovalConflictException(
                "The approval was changed by another request. " +
                "Reload the requisition and try again.",
                exception);
        }
        catch (DbUpdateException exception)
            when (IsUniqueConstraintViolation(exception))
        {
            throw new ApprovalConflictException(
                "The approval data was already created or changed by another " +
                "request. Reload the requisition and try again.",
                exception);
        }
    }

    private static bool IsUniqueConstraintViolation(
        DbUpdateException exception)
    {
        return exception.InnerException is SqlException sqlException &&
            (sqlException.Number == 2601 || sqlException.Number == 2627);
    }
}