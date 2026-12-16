using Approvals.Application.Contracts;
using Planning.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Adapts the Planning application service to the read-only contract used by
/// the approval inbox. The Approvals module never accesses the Planning
/// DbContext directly.
/// </summary>
public sealed class ApprovalPpmpLookup(
    IPpmpService ppmpService) : IApprovalPpmpLookup
{
    public async Task<ApprovalPpmpInfo?> GetAsync(
        Guid ppmpId,
        CancellationToken cancellationToken = default)
    {
        var ppmp = await ppmpService.GetByIdForIntegrationAsync(
            ppmpId, cancellationToken);

        return ppmp is null
            ? null
            : new ApprovalPpmpInfo(
                ppmp.Id,
                ppmp.Code,
                ppmp.DepartmentId,
                ppmp.CreatedByEmployeeId,
                ppmp.SubmittedAtUtc,
                ppmp.Status);
    }
}
