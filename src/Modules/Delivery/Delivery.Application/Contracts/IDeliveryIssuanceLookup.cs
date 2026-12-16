namespace Delivery.Application.Contracts;

/// <summary>
/// Read-only lookup of a formal Requisitions issuance document, used to
/// validate fulfillment-linked deliveries without referencing the Requisitions
/// module directly.
/// </summary>
public interface IDeliveryIssuanceLookup
{
    Task<DeliveryIssuanceSource?> GetIssuanceAsync(
        Guid issuanceId,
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
    decimal QuantityIssued);
