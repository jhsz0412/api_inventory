using Planning.Application.Contracts;

namespace InventoryManagement.UnitTests.Planning;

/// <summary>
/// Narrow approval-read fake used by the PPMP service tests. The real adapter
/// lives in the API host.
/// </summary>
internal sealed class FakePpmpApprovalAccessProvider(
    bool isAssignedApprover = false) : IPpmpApprovalAccessProvider
{
    public Task<bool> IsAssignedApproverAsync(
        Guid ppmpId,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(isAssignedApprover);
    }
}
