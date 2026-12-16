using Approvals.Application.DTOs.Approvals;
using Approvals.Domain.Entities;
using Approvals.Domain.Enums;

namespace Approvals.Application.Interfaces;

public interface IApprovalsRepository
{
    Task<DepartmentApprovalWorkflow?> GetWorkflowByIdAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<DepartmentApprovalWorkflow>> GetWorkflowsByDepartmentAsync(
        Guid departmentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The single active workflow for a department and approval type. Reads are
    /// scoped by type because a department keeps one active workflow per
    /// business process.
    /// </summary>
    Task<DepartmentApprovalWorkflow?> GetActiveWorkflowByDepartmentAsync(
        Guid departmentId,
        ApprovalType approvalType,
        CancellationToken cancellationToken = default);

    Task<RequisitionApproval?> GetApprovalByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<RequisitionApproval>>
        GetApprovalsByRequisitionIdsAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default);

    Task<PpmpApproval?> GetPpmpApprovalByPpmpIdAsync(
        Guid ppmpId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<ApprovalAuditLog>> GetAuditLogsByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<ApprovalAuditLog>> GetAuditLogsByWorkflowIdAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Pending steps assigned to the approver across every business process
    /// that has an approval chain. Only the earliest pending step of an open
    /// process is current, so later steps do not appear before their turn.
    /// </summary>
    Task<PendingApprovalItemPage> GetPendingApprovalItemsByApproverAsync(
        Guid approverEmployeeId,
        Guid? departmentId,
        int skip,
        int take,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a transaction for a multi-save unit of work such as activating a
    /// workflow (deactivate the previous one, then activate the new one).
    /// </summary>
    Task<IApprovalsTransaction> BeginTransactionAsync(
        CancellationToken cancellationToken = default);

    void AddWorkflow(DepartmentApprovalWorkflow workflow);

    /// <summary>
    /// Stages replacement steps as new rows. Step ids are assigned by the
    /// domain and the entities are attached to a tracked workflow, so they must
    /// be added explicitly; otherwise EF treats them as existing rows and tries
    /// to update records that were never inserted.
    /// </summary>
    void AddWorkflowSteps(IEnumerable<DepartmentApprovalWorkflowStep> steps);

    void AddApproval(RequisitionApproval approval);

    void AddPpmpApproval(PpmpApproval approval);

    void AddAuditLog(ApprovalAuditLog auditLog);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);
}
