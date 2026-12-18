using Delivery.Application.Contracts;

namespace InventoryManagement.UnitTests.Delivery;

internal sealed class FakeDeliveryIssuanceLookup
    : IDeliveryIssuanceLookup
{
    public Dictionary<Guid, DeliveryIssuanceSource> Issuances { get; } = [];

    public Task<IReadOnlyList<DeliveryIssuanceSource>> GetIssuancesAsync(
        IReadOnlyCollection<Guid>? issuanceIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DeliveryIssuanceSource>>(Issuances.Values
            .Where(issuance => issuanceIds?.Contains(issuance.IssuanceId) ?? issuance.Status == "Issued")
            .ToArray());

    public Task<DeliveryIssuanceSource?> GetIssuanceAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default)
    {
        Issuances.TryGetValue(issuanceId, out var issuance);

        return Task.FromResult(issuance);
    }
}

internal sealed class FakeDeliveryProcessingDepartmentDirectory(
    Guid? departmentId) : IProcessingDepartmentDirectory
{
    public Guid? DepartmentId { get; set; } = departmentId;

    public Task<Guid?> GetProcessingDepartmentIdAsync(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(DepartmentId);
    }
}
