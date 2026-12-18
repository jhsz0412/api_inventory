namespace Delivery.Application.DTOs;

public sealed record DeliveryIssuanceOption(
    Guid IssuanceId,
    string IssuanceNumber,
    Guid RequisitionId,
    string? RequisitionNumber,
    string? DepartmentName,
    Guid? FulfillmentId);

public sealed record DeliveryIssuanceAvailability(
    DeliveryIssuanceOption Reference,
    string Status,
    IReadOnlyList<DeliveryIssuanceQuantity> Items);

public sealed record DeliveryIssuanceQuantity(
    Guid InventoryItemId,
    Guid StorageLocationId,
    string? ItemName,
    string? UnitOfMeasure,
    string? StorageLocationCode,
    string? WarehouseName,
    decimal QuantityIssued,
    decimal QuantityRemaining,
    decimal QuantityPrepared);
