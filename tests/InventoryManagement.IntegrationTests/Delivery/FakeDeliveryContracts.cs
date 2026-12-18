using Delivery.Application.Contracts;

namespace InventoryManagement.IntegrationTests.Delivery;

internal sealed class FakeDeliveryIssuanceLookup
    : IDeliveryIssuanceLookup
{
    public DeliveryIssuanceSource? Issuance { get; init; }

    public Task<IReadOnlyList<DeliveryIssuanceSource>> GetIssuancesAsync(
        IReadOnlyCollection<Guid>? issuanceIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DeliveryIssuanceSource>>(
            Issuance is not null && (issuanceIds is null || issuanceIds.Contains(Issuance.IssuanceId))
                ? [Issuance] : []);

    public Task<DeliveryIssuanceSource?> GetIssuanceAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Issuance?.IssuanceId == issuanceId ? Issuance : null);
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
