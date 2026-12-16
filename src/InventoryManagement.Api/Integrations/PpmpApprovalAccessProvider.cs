using Approvals.Application.Interfaces;
using Planning.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Adapts the Approvals PPMP approval service to the narrow read-access
/// contract used by Planning. Planning never references Approvals directly.
/// </summary>
public sealed class PpmpApprovalAccessProvider(
    IPpmpApprovalService approvalService) : IPpmpApprovalAccessProvider
{
    public Task<bool> IsAssignedApproverAsync(
        Guid ppmpId,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        return approvalService.IsAssignedApproverAsync(
            ppmpId, employeeId, cancellationToken);
    }
}
