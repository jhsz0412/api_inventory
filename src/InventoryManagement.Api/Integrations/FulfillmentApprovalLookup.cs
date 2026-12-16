using Approvals.Application.Interfaces;
using Approvals.Domain.Enums;
using Fulfillment.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

public sealed class FulfillmentApprovalLookup(
    IRequisitionApprovalService approvalService)
    : IFulfillmentApprovalLookup
{
    public async Task<IReadOnlyDictionary<Guid, FulfillmentApprovalInfo>>
        GetApprovalsAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default)
    {
        if (requisitionIds.Count == 0)
            return new Dictionary<Guid, FulfillmentApprovalInfo>();

        var approvals = await approvalService.GetByRequisitionIdsAsync(
            requisitionIds,
            cancellationToken);

        return approvals.ToDictionary(
            pair => pair.Key,
            pair => new FulfillmentApprovalInfo(
                pair.Key,
                pair.Value.IsCompleted,
                pair.Value.IsRejected,
                pair.Value.CompletedAtUtc,
                pair.Value.Steps
                    .Select(step => new FulfillmentApprovalStepInfo(
                        step.SequenceOrder,
                        step.ApproverEmployeeId,
                        step.Status.ToString(),
                        step.ActedAtUtc,
                        step.Comments))
                    .ToArray()));
    }
}
