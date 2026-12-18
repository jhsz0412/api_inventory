namespace Fulfillment.Domain.Entities;

public sealed class DeliveryReceipt
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid RequestId { get; init; }
    public required Guid DeliveryId { get; init; }
    public required Guid RequisitionId { get; init; }
    public required Guid IssuanceId { get; init; }
    public required Guid RecordedByEmployeeId { get; init; }
    public required Guid ReceivedByEmployeeId { get; init; }
    public required Guid ReceiverDepartmentId { get; init; }
    public required string ReceiverName { get; init; }
    public required string ReceiverDepartment { get; init; }
    public required string PreviousStatus { get; init; }
    public required string NewStatus { get; init; }
    public DateTime ReceivedAtUtc { get; init; } = DateTime.UtcNow;
    public string? Remarks { get; init; }
    public List<DeliveryReceiptLine> Lines { get; init; } = [];
}

public sealed class DeliveryReceiptLine
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid DeliveryReceiptId { get; private set; }
    public required Guid DeliveryItemId { get; init; }
    public required Guid IssuanceItemId { get; init; }
    public required Guid RequisitionItemId { get; init; }
    public required decimal QuantityReceived { get; init; }
}
