namespace Fulfillment.Application.Contracts;

public interface IReceivingDeliverySource
{
    Task<IReadOnlyList<ReceivingDelivery>> GetDispatchedAsync(
        CancellationToken cancellationToken, Guid? requisitionId = null);
    Task<ReceivingDelivery?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<ReceivingIssuance?> GetIssuanceAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ReceivingEmployee>> GetActiveReceiversAsync(CancellationToken cancellationToken);
}

public interface IReceivingStockReturn
{
    Task<WarehouseReturnReference> RestockAsync(Guid issuanceId, Guid requestId, Guid locationId,
        string reason, IReadOnlyDictionary<Guid, decimal> quantitiesByIssuanceItem,
        CancellationToken cancellationToken);
}

public sealed record WarehouseReturnReference(Guid Id, string Number);

public sealed record ReceivingDelivery(
    Guid Id, string Number, Guid RequisitionId, string? RequisitionNumber,
    string? RequestingDepartment, Guid? FulfillmentId, Guid? IssuanceId,
    DateTime? DispatchedAtUtc, bool IsDispatched, IReadOnlyList<ReceivingDeliveryLine> Items);

public sealed record ReceivingDeliveryLine(
    Guid Id, Guid InventoryItemId, Guid StorageLocationId, decimal QuantityDispatched);

public sealed record ReceivingIssuance(
    Guid Id, Guid RequisitionId, string Number, string Status, IReadOnlyList<ReceivingIssuanceLine> Lines);

public sealed record ReceivingIssuanceLine(
    Guid Id, Guid RequisitionItemId, Guid InventoryItemId, Guid StorageLocationId,
    decimal QuantityIssued, string? ItemName, string? UnitOfMeasure, string? LocationCode);

public sealed record ReceivingEmployee(Guid Id, string Name, Guid DepartmentId, string Department);
