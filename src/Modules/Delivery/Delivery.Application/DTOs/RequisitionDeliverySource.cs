namespace Delivery.Application.DTOs;

public sealed record RequisitionDeliverySource(
    Guid RequisitionId,
    string RequisitionNumber,
    string Status,
    Guid DepartmentId,
    IReadOnlyCollection<RequisitionDeliveryItemSource> Items);

public sealed record RequisitionDeliveryItemSource(
    Guid InventoryItemId,
    decimal QuantityRequested);
