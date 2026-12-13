using Approvals.Application.DTOs.Approvals;
using Approvals.Application.Interfaces;
using Approvals.Domain.Enums;
using Requisitions.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Adapts the Approvals application service to the read-only contract used by
/// the Requisitions module to print the RIS signatories.
/// </summary>
public sealed class RequisitionApprovalSummaryProvider(
    IRequisitionApprovalService approvalService)
    : IRequisitionApprovalSummaryProvider
{
    public async Task<IReadOnlyDictionary<Guid, RequisitionApprovalSummary>>
        GetSummariesAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default)
    {
        if (requisitionIds.Count == 0)
            return new Dictionary<Guid, RequisitionApprovalSummary>();

        var approvals = await approvalService.GetByRequisitionIdsAsync(
            requisitionIds, cancellationToken);

        return approvals.ToDictionary(
            pair => pair.Key,
            pair => Map(pair.Key, pair.Value));
    }

    public async Task<bool> IsAssignedApproverAsync(
        Guid requisitionId,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        return await approvalService.IsAssignedApproverAsync(
            requisitionId,
            employeeId,
            cancellationToken);
    }

    private static RequisitionApprovalSummary Map(
        Guid requisitionId,
        RequisitionApprovalResponse approval)
    {
        // The final approved step is the employee whose action actually
        // approved the requisition. Intermediate approvers are not used.
        var finalApprovedStep = approval.IsCompleted
            ? approval.Steps
                .Where(step => step.Status == ApprovalStepStatus.Approved)
                .OrderByDescending(step => step.SequenceOrder)
                .FirstOrDefault()
            : null;

        return new RequisitionApprovalSummary(
            requisitionId,
            approval.IsCompleted,
            approval.IsRejected,
            approval.CurrentApproverEmployeeId,
            finalApprovedStep?.ApproverEmployeeId,
            finalApprovedStep?.ActedAtUtc);
    }
}
