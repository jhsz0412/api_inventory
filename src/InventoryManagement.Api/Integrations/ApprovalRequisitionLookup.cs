using Approvals.Application.Contracts;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Adapts the Requisitions application service to the read-only contract used
/// by the approval inbox. The Approvals module never accesses the Requisitions
/// DbContext directly.
/// </summary>
public sealed class ApprovalRequisitionLookup(
    IRequisitionService requisitionService) : IApprovalRequisitionLookup
{
    public async Task<ApprovalRequisitionInfo?> GetAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await requisitionService.GetByIdForIntegrationAsync(
            requisitionId, cancellationToken);

        return requisition is null
            ? null
            : new ApprovalRequisitionInfo(
                requisition.Id,
                requisition.RequisitionNumber,
                requisition.DepartmentId,
                requisition.RequestedByEmployeeId,
                requisition.RequestedAtUtc,
                requisition.Status,
                requisition.RequestedBy?.FullName);
    }
}
