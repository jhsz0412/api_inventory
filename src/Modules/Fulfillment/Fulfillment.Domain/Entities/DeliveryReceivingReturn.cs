namespace Fulfillment.Domain.Entities;

public sealed class DeliveryReceivingReturn
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid RequestId { get; init; }
    public required Guid DeliveryId { get; init; }
    public required Guid DeliveryItemId { get; init; }
    public required Guid RequisitionId { get; init; }
    public required Guid IssuanceId { get; init; }
    public required decimal QuantityReturned { get; init; }
    public required string Reason { get; init; }
    public required Guid ProcessedByEmployeeId { get; init; }
    public DateTime ReturnedAtUtc { get; init; } = DateTime.UtcNow;
    public Guid? StorageLocationId { get; init; }
    public string? StorageLocationLabel { get; init; }
    public Guid? WarehouseReturnId { get; private set; }
    public string? WarehouseReturnNumber { get; private set; }

    public void RecordStockReceipt(Guid returnId, string returnNumber)
    {
        if (WarehouseReturnId.HasValue || returnId == Guid.Empty || string.IsNullOrWhiteSpace(returnNumber))
            throw new InvalidOperationException("A valid warehouse return may be linked only once.");

        WarehouseReturnId = returnId;
        WarehouseReturnNumber = returnNumber;
    }
}
