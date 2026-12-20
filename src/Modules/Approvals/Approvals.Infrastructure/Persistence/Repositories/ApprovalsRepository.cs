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
            .OrderBy(x => x.ApprovalType)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<DepartmentApprovalWorkflow?>
        GetActiveWorkflowByDepartmentAsync(
            Guid departmentId,
            ApprovalType approvalType,
            CancellationToken cancellationToken = default)
    {
        // Order deterministically so that, even if more than one active
        // workflow exists because of bad data, the same one is always chosen.
        return await _context.DepartmentApprovalWorkflows
            .Include(x => x.Steps)
            .Where(x =>
                x.DepartmentId == departmentId &&
                x.ApprovalType == approvalType &&
                x.IsActive)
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
            .Where(x => x.RequisitionId == requisitionId)
            .OrderByDescending(x => x.StartedAtUtc)
            .ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);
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
            .Where(x => x.Id == _context.RequisitionApprovals
                .Where(candidate => candidate.RequisitionId == x.RequisitionId)
                .OrderByDescending(candidate => candidate.StartedAtUtc)
                .ThenByDescending(candidate => candidate.Id)
                .Select(candidate => candidate.Id)
                .First())
            .ToListAsync(cancellationToken);
    }

    public async Task<PpmpApproval?> GetPpmpApprovalByPpmpIdAsync(
        Guid ppmpId,
        CancellationToken cancellationToken = default)
    {
        // A PPMP can have several historical processes after being returned for
        // revision. Only the newest one is relevant to the caller.
        return await _context.PpmpApprovals
            .Include(x => x.Steps)
            .Where(x => x.PpmpId == ppmpId)
            .OrderByDescending(x => x.StartedAtUtc)
            .ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);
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

    public async Task<PendingApprovalItemPage>
        GetPendingApprovalItemsByApproverAsync(
            Guid approverEmployeeId,
            Guid? departmentId,
            int skip,
            int take,
            CancellationToken cancellationToken = default)
    {
        // Requisition and PPMP approvals are separate tables in the same
        // database, so the union is done in SQL. Only the earliest pending
        // step of each open process is the current step.
        //
        // The union projects plain columns only. A correlated subquery inside
        // the projection cannot be combined with a set operation, so the step
        // total is loaded separately for the rows on the requested page.
        var requisitionSteps =
            from step in _context.RequisitionApprovalSteps.AsNoTracking()
            join approval in _context.RequisitionApprovals.AsNoTracking()
                on step.RequisitionApprovalId equals approval.Id
            where step.ApproverEmployeeId == approverEmployeeId
                  && step.Status == ApprovalStepStatus.Pending
                  && !approval.IsCompleted
                  && !approval.IsRejected
                  && !approval.IsCancelled
                  && (!departmentId.HasValue
                      || approval.DepartmentId == departmentId.Value)
                  && !_context.RequisitionApprovalSteps.Any(earlier =>
                      earlier.RequisitionApprovalId == step.RequisitionApprovalId
                      && earlier.Status == ApprovalStepStatus.Pending
                      && earlier.SequenceOrder < step.SequenceOrder)
            select new
            {
                ApprovalType = ApprovalType.Requisition,
                ApprovalId = approval.Id,
                SubjectId = approval.RequisitionId,
                approval.DepartmentId,
                StepId = step.Id,
                step.ApproverEmployeeId,
                step.SequenceOrder,
                approval.IsCompleted,
                approval.IsRejected,
                IsCancelled = false,
                approval.StartedAtUtc
            };

        var ppmpSteps =
            from step in _context.PpmpApprovalSteps.AsNoTracking()
            join approval in _context.PpmpApprovals.AsNoTracking()
                on step.PpmpApprovalId equals approval.Id
            where step.ApproverEmployeeId == approverEmployeeId
                  && step.Status == ApprovalStepStatus.Pending
                  && !approval.IsCompleted
                  && !approval.IsRejected
                  && !approval.IsCancelled
                  && !approval.IsCancelled
                  && (!departmentId.HasValue
                      || approval.DepartmentId == departmentId.Value)
                  && !_context.PpmpApprovalSteps.Any(earlier =>
                      earlier.PpmpApprovalId == step.PpmpApprovalId
                      && earlier.Status == ApprovalStepStatus.Pending
                      && earlier.SequenceOrder < step.SequenceOrder)
            select new
            {
                ApprovalType = ApprovalType.Ppmp,
                ApprovalId = approval.Id,
                SubjectId = approval.PpmpId,
                approval.DepartmentId,
                StepId = step.Id,
                step.ApproverEmployeeId,
                step.SequenceOrder,
                approval.IsCompleted,
                approval.IsRejected,
                approval.IsCancelled,
                approval.StartedAtUtc
            };

        // Order after the union so pagination is applied to one merged
        // sequence instead of independently to each source.
        var query = requisitionSteps
            .Concat(ppmpSteps)
            .OrderBy(item => item.StartedAtUtc)
            .ThenBy(item => item.ApprovalId)
            .ThenBy(item => item.SequenceOrder);

        var totalCount = await query.CountAsync(cancellationToken);

        var page = await query
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        // Load the step total for the rows on this page. Two grouped queries
        // keep the union translatable without a query per row.
        var totalSteps =
            new Dictionary<(ApprovalType Type, Guid ApprovalId), int>();

        var requisitionApprovalIds = page
            .Where(row => row.ApprovalType == ApprovalType.Requisition)
            .Select(row => row.ApprovalId)
            .Distinct()
            .ToArray();

        if (requisitionApprovalIds.Length > 0)
        {
            var counts = await _context.RequisitionApprovalSteps
                .AsNoTracking()
                .Where(step => requisitionApprovalIds.Contains(
                    step.RequisitionApprovalId))
                .GroupBy(step => step.RequisitionApprovalId)
                .Select(group => new
                {
                    ApprovalId = group.Key,
                    Total = group.Count()
                })
                .ToListAsync(cancellationToken);

            foreach (var count in counts)
            {
                totalSteps[(ApprovalType.Requisition, count.ApprovalId)] =
                    count.Total;
            }
        }

        var ppmpApprovalIds = page
            .Where(row => row.ApprovalType == ApprovalType.Ppmp)
            .Select(row => row.ApprovalId)
            .Distinct()
            .ToArray();

        if (ppmpApprovalIds.Length > 0)
        {
            var counts = await _context.PpmpApprovalSteps
                .AsNoTracking()
                .Where(step => ppmpApprovalIds.Contains(step.PpmpApprovalId))
                .GroupBy(step => step.PpmpApprovalId)
                .Select(group => new
                {
                    ApprovalId = group.Key,
                    Total = group.Count()
                })
                .ToListAsync(cancellationToken);

            foreach (var count in counts)
            {
                totalSteps[(ApprovalType.Ppmp, count.ApprovalId)] =
                    count.Total;
            }
        }

        var items = page
            .Select(row => new PendingApprovalItemData(
                row.ApprovalType,
                row.ApprovalId,
                row.SubjectId,
                row.DepartmentId,
                row.StepId,
                row.ApproverEmployeeId,
                row.SequenceOrder,
                totalSteps.GetValueOrDefault((row.ApprovalType, row.ApprovalId)),
                row.IsCompleted,
                row.IsRejected,
                row.IsCancelled,
                row.StartedAtUtc))
            .ToArray();

        return new PendingApprovalItemPage(items, totalCount);
    }

    public async Task<IApprovalsTransaction> BeginTransactionAsync(
        CancellationToken cancellationToken = default)
    {
        // The in-memory provider used by the unit tests has no transactional
        // support; saves are applied straight away there.
        if (!_context.Database.IsRelational())
            return new NoOpApprovalsTransaction();

        var transaction =
            await _context.Database.BeginTransactionAsync(cancellationToken);

        return new ApprovalsTransaction(transaction);
    }

    public void AddWorkflow(DepartmentApprovalWorkflow workflow)
    {
        _context.DepartmentApprovalWorkflows.Add(workflow);
    }

    public void AddWorkflowSteps(
        IEnumerable<DepartmentApprovalWorkflowStep> steps)
    {
        _context.DepartmentApprovalWorkflowSteps.AddRange(steps);
    }

    public void AddApproval(RequisitionApproval approval)
    {
        _context.RequisitionApprovals.Add(approval);
    }

    public void AddPpmpApproval(PpmpApproval approval)
    {
        _context.PpmpApprovals.Add(approval);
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
