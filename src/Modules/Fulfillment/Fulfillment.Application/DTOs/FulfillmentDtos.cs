namespace Fulfillment.Application.DTOs;

public sealed record FulfillmentQueueItemResponse(
    Guid RequisitionId,
    string RequisitionNumber,
    Guid RequestingDepartmentId,
    string? RequestingDepartmentCode,
    string? RequestingDepartmentName,
    Guid RequestedByEmployeeId,
    string? RequestedByEmployeeName,
    DateTime RequestedAtUtc,
    DateTime FinalApprovedAtUtc,
    int ItemCount,
    string FulfillmentStatus,
    Guid? FulfillmentId,
    Guid? AcceptedByEmployeeId,
    string? AcceptedByEmployeeName,
    DateTime? AcceptedAtUtc,
    Guid? ProcessingEmployeeId,
    string? ProcessingEmployeeName,
    int ItemsPrepared,
    int ItemsFullyPrepared,
    decimal TotalPreparedQuantity,
    decimal TotalApprovedQuantity);

public sealed record FulfillmentDetailsResponse(
    Guid FulfillmentId,
    Guid RequisitionId,
    string RequisitionNumber,
    Guid RequestingDepartmentId,
    string? RequestingDepartmentCode,
    string? RequestingDepartmentName,
    Guid RequestedByEmployeeId,
    string? RequestedByEmployeeName,
    DateTime RequestedAtUtc,
    string Purpose,
    DateTime FinalApprovedAtUtc,
    string FulfillmentStatus,
    Guid AcceptedByEmployeeId,
    string? AcceptedByEmployeeName,
    DateTime AcceptedAtUtc,
    Guid? ProcessingEmployeeId,
    string? ProcessingEmployeeName,
    bool IsVerified,
    Guid? VerifiedByEmployeeId,
    DateTime? VerifiedAtUtc,
    Guid? ReceivedByEmployeeId,
    DateTime? LastReceivedAtUtc,
    DateTime? CompletedAtUtc,
    string? HoldReason,
    FulfillmentApprovalResponse Approval,
    IReadOnlyCollection<FulfillmentItemResponse> Items,
    IReadOnlyCollection<FulfillmentPickingRecordResponse> PickingRecords,
    IReadOnlyCollection<FulfillmentPackageResponse> Packages,
    IReadOnlyCollection<FulfillmentEventResponse> Events,
    IReadOnlyCollection<FulfillmentIssuanceHistoryItemResponse> Issuances);

public sealed record FulfillmentApprovalResponse(
    bool IsCompleted,
    bool IsRejected,
    DateTime? CompletedAtUtc,
    IReadOnlyCollection<FulfillmentApprovalStepResponse> Steps);

public sealed record FulfillmentApprovalStepResponse(
    int SequenceOrder,
    Guid ApproverEmployeeId,
    string? ApproverEmployeeName,
    string Status,
    DateTime? ActedAtUtc,
    string? Comments);

public sealed record FulfillmentItemResponse(
    Guid FulfillmentItemId,
    Guid RequisitionItemId,
    Guid InventoryItemId,
    string? StockNumber,
    string? ItemName,
    string? UnitOfMeasure,
    decimal ApprovedQuantity,
    decimal AllocatedQuantity,
    decimal PreparedQuantity,
    decimal PackedQuantity,
    decimal IssuedQuantity,
    decimal ReceivedQuantity,
    decimal OutstandingQuantity,
    decimal RemainingToAllocateQuantity,
    decimal RemainingToPrepareQuantity,
    decimal RemainingToPackQuantity,
    decimal PreparedNotIssuedQuantity,
    decimal PackedNotIssuedQuantity,
    decimal OutstandingToReceiveQuantity,
    decimal AvailableQuantity,
    Guid? WarehouseId,
    string? WarehouseCode,
    string? WarehouseName,
    Guid? StorageLocationId,
    string? StorageLocationCode,
    string? StorageLocationName);

public sealed record FulfillmentPickingRecordResponse(
    Guid PickingRecordId,
    Guid RequisitionItemId,
    Guid InventoryItemId,
    string? StockNumber,
    string? ItemName,
    string? UnitOfMeasure,
    Guid WarehouseId,
    string? WarehouseCode,
    string? WarehouseName,
    Guid StorageLocationId,
    string? StorageLocationCode,
    string? StorageLocationName,
    decimal QuantityPicked,
    Guid PickedByEmployeeId,
    string? PickedByEmployeeName,
    string? Remarks,
    DateTime PickedAtUtc);

public sealed record FulfillmentPackageResponse(
    Guid PackageId,
    string PackageNumber,
    Guid PackedByEmployeeId,
    string? PackedByEmployeeName,
    string? Remarks,
    DateTime PackedAtUtc,
    IReadOnlyCollection<FulfillmentPackageItemResponse> Items);

public sealed record FulfillmentPackageItemResponse(
    Guid PackageItemId,
    Guid RequisitionItemId,
    Guid InventoryItemId,
    string? StockNumber,
    string? ItemName,
    string? UnitOfMeasure,
    decimal QuantityPacked);

public sealed record FulfillmentEventResponse(
    Guid Id,
    string EventType,
    Guid EmployeeId,
    string? EmployeeName,
    Guid? DepartmentId,
    Guid? RequisitionItemId,
    Guid? InventoryItemId,
    decimal? PreviousQuantity,
    decimal? NewQuantity,
    string? ReferenceNumber,
    string? Remarks,
    DateTime OccurredAtUtc);

public sealed record FulfillmentIssuanceHistoryItemResponse(
    Guid IssuanceId,
    string IssuanceNumber,
    DateTime IssuedAtUtc,
    string Status,
    string? Remarks,
    IReadOnlyCollection<FulfillmentIssuanceHistoryLineResponse> Lines);

public sealed record FulfillmentIssuanceHistoryLineResponse(
    Guid RequisitionItemId,
    Guid InventoryItemId,
    Guid StorageLocationId,
    decimal QuantityIssued);

public sealed class AllocateFulfillmentItemRequest
{
    public decimal Quantity { get; init; }

    public string? Remarks { get; init; }
}

public sealed class PrepareFulfillmentItemRequest
{
    public Guid WarehouseId { get; init; }

    public Guid StorageLocationId { get; init; }

    public decimal Quantity { get; init; }

    public string? Remarks { get; init; }
}

public sealed class CreateFulfillmentPackageRequest
{
    /// <summary>
    /// Client idempotency identifier. Replaying the same package request
    /// returns the existing package without packing the quantities twice.
    /// </summary>
    public Guid RequestId { get; init; }

    public string? PackageNumber { get; init; }

    public string? Remarks { get; init; }

    public List<CreateFulfillmentPackageItemRequest> Items { get; init; } = [];
}

public sealed class CreateFulfillmentPackageItemRequest
{
    public Guid RequisitionItemId { get; init; }

    public decimal QuantityPacked { get; init; }
}

public sealed class VerifyFulfillmentRequest
{
    public string? Remarks { get; init; }
}

public sealed class IssueFulfillmentRequest
{
    /// <summary>
    /// Client idempotency identifier. Replaying the same request returns the
    /// same issuance without deducting stock again.
    /// </summary>
    public Guid RequestId { get; init; }

    public string? Remarks { get; init; }

    public List<IssueFulfillmentItemRequest> Items { get; init; } = [];
}

public sealed class IssueFulfillmentItemRequest
{
    public Guid RequisitionItemId { get; init; }

    public decimal QuantityIssued { get; init; }
}

public sealed class HoldFulfillmentRequest
{
    public string Reason { get; init; } = string.Empty;
}

public sealed record FulfillmentWarehouseResponse(
    Guid WarehouseId,
    string Code,
    string Name,
    bool IsActive);

public sealed record FulfillmentStorageLocationResponse(
    Guid StorageLocationId,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    string Code,
    string Name,
    bool IsActive);

public sealed record FulfillmentAvailabilityResponse(
    Guid InventoryItemId,
    decimal TotalAvailable,
    IReadOnlyCollection<FulfillmentLocationAvailabilityResponse> Locations);

public sealed record FulfillmentLocationAvailabilityResponse(
    Guid WarehouseId,
    Guid StorageLocationId,
    decimal QuantityOnHand);

public sealed record FulfillmentPickingDocumentResponse(
    Guid FulfillmentId,
    Guid RequisitionId,
    string RequisitionNumber,
    Guid RequestingDepartmentId,
    string? RequestingDepartmentCode,
    string? RequestingDepartmentName,
    Guid ProcessingDepartmentId,
    string? ProcessingDepartmentCode,
    string? ProcessingDepartmentName,
    DateTime GeneratedAtUtc,
    IReadOnlyCollection<FulfillmentPickingDocumentLineResponse> Lines);

public sealed record FulfillmentPickingDocumentLineResponse(
    Guid PickingRecordId,
    Guid RequisitionItemId,
    Guid InventoryItemId,
    string? StockNumber,
    string? ItemName,
    string? UnitOfMeasure,
    Guid WarehouseId,
    string? WarehouseCode,
    string? WarehouseName,
    Guid StorageLocationId,
    string? StorageLocationCode,
    string? StorageLocationName,
    decimal QuantityPicked,
    Guid PickedByEmployeeId,
    string? PickedByEmployeeName,
    string? Remarks,
    DateTime PickedAtUtc);

public sealed record FulfillmentPackingDocumentResponse(
    Guid FulfillmentId,
    Guid RequisitionId,
    string RequisitionNumber,
    Guid RequestingDepartmentId,
    string? RequestingDepartmentCode,
    string? RequestingDepartmentName,
    Guid ProcessingDepartmentId,
    string? ProcessingDepartmentCode,
    string? ProcessingDepartmentName,
    DateTime GeneratedAtUtc,
    int PackageCount,
    decimal TotalQuantityPacked,
    IReadOnlyCollection<FulfillmentPackingDocumentPackageResponse> Packages);

public sealed record FulfillmentPackingDocumentPackageResponse(
    Guid PackageId,
    string PackageNumber,
    Guid PackedByEmployeeId,
    string? PackedByEmployeeName,
    string? Remarks,
    DateTime PackedAtUtc,
    IReadOnlyCollection<FulfillmentPackingDocumentItemResponse> Items);

public sealed record FulfillmentPackingDocumentItemResponse(
    Guid RequisitionItemId,
    Guid InventoryItemId,
    string? StockNumber,
    string? ItemName,
    string? UnitOfMeasure,
    decimal QuantityPacked);

public sealed record FulfillmentDashboardResponse(
    string AccessScope,
    Guid? DepartmentId,
    FulfillmentDashboardSummaryResponse Summary,
    IReadOnlyCollection<FulfillmentDashboardRequisitionProgressResponse> Requisitions,
    IReadOnlyCollection<FulfillmentDashboardDeliveryProgressResponse> Deliveries,
    FulfillmentDashboardOperationsResponse? Operations,
    FulfillmentDashboardRequestingResponse? Requesting,
    FulfillmentDashboardInventoryResponse? Inventory = null);

public sealed record FulfillmentDashboardInventoryResponse(
    int TotalItems,
    int TotalStockBalances,
    int LowStockItems,
    int OutOfStockItems,
    decimal TotalQuantityOnHand,
    IReadOnlyCollection<FulfillmentDashboardStockMovementResponse> RecentStockMovements,
    IReadOnlyCollection<FulfillmentDashboardRequisitionActivityResponse> RecentRequisitions);

public sealed record FulfillmentDashboardStockMovementResponse(
    Guid TransactionId,
    Guid InventoryItemId,
    string ItemCode,
    string ItemName,
    string TransactionType,
    decimal Quantity,
    decimal QuantityBefore,
    decimal QuantityAfter,
    string? ReferenceNumber,
    string? Remarks,
    string? StorageLocationCode,
    string? StorageLocationName,
    Guid? RequisitionId,
    string? RequisitionNumber,
    DateTime CreatedAtUtc);

public sealed record FulfillmentDashboardRequisitionActivityResponse(
    Guid RequisitionId,
    string RequisitionNumber,
    string? DepartmentName,
    string Status,
    DateTime RequestedAtUtc,
    int ItemCount,
    string Purpose);

public sealed record FulfillmentDashboardSummaryResponse(
    int OpenRequisitions,
    int CompletedRequisitions,
    int OpenDeliveries,
    int DispatchedDeliveries);

public sealed record FulfillmentDashboardRequisitionProgressResponse(
    Guid RequisitionId,
    string RequisitionNumber,
    string FulfillmentStatus,
    DateTime? FinalApprovedAtUtc,
    int ItemCount,
    decimal ApprovedQuantity,
    decimal IssuedQuantity,
    decimal ReceivedQuantity);

public sealed record FulfillmentDashboardDeliveryProgressResponse(
    Guid DeliveryId,
    Guid RequisitionId,
    string DeliveryNumber,
    string Status,
    DateTime CreatedAtUtc,
    DateTime? ReadyForDispatchAtUtc,
    DateTime? DispatchedAtUtc,
    string? ReceivingStatus);

public sealed record FulfillmentDashboardOperationsResponse(
    int PendingAcceptance,
    int InProgress,
    int OnHold,
    int PreparingDeliveries,
    int ReadyForDispatchDeliveries,
    int DispatchedDeliveries,
    int AcceptedFulfillmentRecords,
    int IssuedFulfillmentRecords,
    int ItemsBeingPrepared,
    int ItemsAwaitingVerification,
    int ItemsReadyForIssuance,
    int DispatchedAwaitingReceivingDeliveries,
    int PartiallyReceivedDeliveries,
    int OpenDiscrepancies,
    int UnderReviewDiscrepancies,
    int ResolvedDiscrepancies,
    int CompletedFulfillments,
    FulfillmentDashboardTimingsResponse Timings,
    IReadOnlyCollection<FulfillmentDashboardActivityResponse> RecentActivity);

public sealed record FulfillmentDashboardTimingsResponse(
    FulfillmentDashboardDurationResponse ApprovalToAcceptance,
    FulfillmentDashboardDurationResponse AcceptanceToVerification,
    FulfillmentDashboardDurationResponse IssuanceToDispatch,
    FulfillmentDashboardDurationResponse DispatchToFirstReceiving);

public sealed record FulfillmentDashboardDurationResponse(
    double? AverageHours,
    int SampleCount);

public sealed record FulfillmentDashboardActivityResponse(
    string Id,
    string ActivityType,
    Guid RequisitionId,
    string? RequisitionNumber,
    string? ReferenceNumber,
    DateTime OccurredAtUtc);

public sealed record FulfillmentDashboardRequestingResponse(
    IReadOnlyCollection<FulfillmentDashboardStatusCountResponse> RequisitionStatuses,
    int ItemCount,
    int ItemsFullyIssued,
    int ItemsPartiallyIssued,
    int ItemsNotIssued,
    decimal ApprovedQuantity,
    decimal IssuedQuantity,
    decimal ReceivedQuantity,
    decimal OutstandingIssueQuantity,
    decimal OutstandingReceiptQuantity,
    int DispatchedDeliveries,
    int ReceivedDeliveries,
    int PartiallyReceivedDeliveries,
    int OutstandingDeliveries,
    int OpenDiscrepancies,
    int UnderReviewDiscrepancies,
    int ResolvedDiscrepancies,
    IReadOnlyCollection<FulfillmentDashboardDiscrepancyResponse> Discrepancies);

public sealed record FulfillmentDashboardStatusCountResponse(
    string Status,
    int Count);

public sealed record FulfillmentDashboardDiscrepancyResponse(
    Guid DiscrepancyId,
    Guid DeliveryId,
    string? DeliveryNumber,
    string? RequisitionNumber,
    string Type,
    string Status,
    decimal DiscrepancyQuantity,
    string Description,
    DateTime RecordedAtUtc,
    DateTime? ResolvedAtUtc);
