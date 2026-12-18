namespace Delivery.Application.Contracts;

public interface IDeliveryIssuanceLookup
{
    Task<DeliveryIssuanceSource?> GetIssuanceAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DeliveryIssuanceSource>> GetIssuancesAsync(
        IReadOnlyCollection<Guid>? issuanceIds,
        CancellationToken cancellationToken = default);
}

public sealed record DeliveryIssuanceSource(
    Guid IssuanceId,
    string IssuanceNumber,
    Guid RequisitionId,
    string Status,
    IReadOnlyCollection<DeliveryIssuanceLineSource> Lines);

public sealed record DeliveryIssuanceLineSource(
    Guid InventoryItemId,
    Guid StorageLocationId,
    decimal QuantityIssued,
    string? ItemName = null,
    string? UnitOfMeasure = null,
    string? StorageLocationCode = null,
    string? WarehouseName = null);
