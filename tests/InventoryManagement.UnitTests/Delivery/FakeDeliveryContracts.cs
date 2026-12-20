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

internal sealed class RecordingDeliveryNotificationSink : IDeliveryNotificationSink
{
    public List<DeliveryNotification> Notifications { get; } = [];

    public int AttemptCount { get; private set; }

    public Exception? Failure { get; set; }

    public Task NotifyAsync(
        DeliveryNotification notification,
        CancellationToken cancellationToken = default)
    {
        AttemptCount++;

        if (Failure is not null)
            throw Failure;

        Notifications.Add(notification);
        return Task.CompletedTask;
    }
}
