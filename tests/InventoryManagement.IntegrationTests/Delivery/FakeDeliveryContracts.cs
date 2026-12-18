using Delivery.Application.Contracts;

namespace InventoryManagement.IntegrationTests.Delivery;

internal sealed class FakeDeliveryIssuanceLookup
    : IDeliveryIssuanceLookup
{
    public Task<DeliveryIssuanceSource?> GetIssuanceAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<DeliveryIssuanceSource?>(null);
    }
}

internal sealed class FakeDeliveryProcessingDepartmentDirectory(Guid? departmentId)
    : IProcessingDepartmentDirectory
{
    public Task<Guid?> GetProcessingDepartmentIdAsync(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(departmentId);
    }
}
