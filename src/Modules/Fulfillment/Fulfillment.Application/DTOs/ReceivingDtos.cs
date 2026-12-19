namespace Fulfillment.Application.DTOs;

public sealed record ReceiveDeliveryRequest(
    Guid RequestId, Guid ReceivedByEmployeeId, IReadOnlyList<ReceiveDeliveryItem> Items,
    string? Remarks, Guid? DeliveryId = null);

public sealed record ReceiveDeliveryItem(Guid DeliveryItemId, decimal QuantityReceived);

public sealed record ConfirmRequisitionReceiptRequest(
    Guid RequestId, IReadOnlyList<ReceiveDeliveryItem> Items);

public sealed record RequisitionReceiptDelivery(
    Guid Id, string DeliveryNumber, string Status, bool CanConfirm,
    IReadOnlyList<RequisitionReceiptItem> Items);

public sealed record RequisitionReceiptItem(
    Guid Id, string? ItemName, string? UnitOfMeasure,
    decimal ExpectedQuantity, decimal ReceivedQuantity, decimal RemainingQuantity);

public sealed record RecordReceivingExceptionRequest(
    Guid RequestId, Guid DeliveryItemId, string Type, decimal Quantity, string Description);

public sealed record ReviewReceivingExceptionRequest(Guid RequestId);

public sealed record ResolveReceivingExceptionRequest(
    Guid RequestId, string Remarks, string ActionTaken, Guid? RelatedReturnId);

public sealed record RecordDeliveryReturnRequest(
    Guid RequestId, Guid DeliveryItemId, decimal Quantity, string Reason, Guid? StorageLocationId,
    bool RestoreStock);

public sealed record ReceivingDeliverySummary(
    Guid Id, string DeliveryNumber, Guid RequisitionId, string? RequisitionNumber,
    string? RequestingDepartment, Guid? FulfillmentId, DateTime DispatchedAtUtc,
    string Status, decimal ExpectedQuantity, decimal ReceivedQuantity, decimal RemainingQuantity,
    int OpenExceptions, int UnderReviewExceptions, int ResolvedExceptions);

public sealed record ReceivingDeliveryDetails(
    ReceivingDeliverySummary Delivery, Guid IssuanceId, string IssuanceNumber,
    IReadOnlyList<ReceivingItemDetails> Items, IReadOnlyList<DeliveryReceiptDetails> Receipts,
    IReadOnlyList<ReceivingExceptionDetails> Exceptions, IReadOnlyList<ReceivingReturnDetails> Returns);

public sealed record ReceivingItemDetails(
    Guid Id, Guid InventoryItemId, string? ItemName, string? UnitOfMeasure, string? StorageLocationCode,
    decimal ExpectedQuantity, decimal ReceivedQuantity, decimal RemainingQuantity, decimal ReturnedQuantity);

public sealed record DeliveryReceiptDetails(
    Guid Id, Guid RecordedByEmployeeId, Guid ReceivedByEmployeeId, Guid ReceiverDepartmentId,
    string ReceiverName, string ReceiverDepartment, string PreviousStatus, string NewStatus,
    DateTime ReceivedAtUtc, string? Remarks, IReadOnlyList<ReceiveDeliveryItem> Items);

public sealed record ReceivingExceptionDetails(
    Guid Id, Guid DeliveryItemId, string Type, string Status, decimal ExpectedQuantity,
    decimal ReceivedQuantity, decimal DiscrepancyQuantity, string Description,
    Guid RecordedByEmployeeId, DateTime RecordedAtUtc, Guid? ReviewedByEmployeeId, DateTime? ReviewedAtUtc,
    Guid? ResolvedByEmployeeId, DateTime? ResolvedAtUtc, string? ResolutionRemarks, string? ActionTaken,
    Guid? RelatedReturnId, string? WarehouseReturnNumber);

public sealed record ReceivingReturnDetails(
    Guid Id, Guid DeliveryItemId, decimal Quantity, string Reason, Guid ProcessedByEmployeeId,
    DateTime ReturnedAtUtc, Guid? StorageLocationId, string? StorageLocationLabel,
    Guid? WarehouseReturnId, string? WarehouseReturnNumber);
