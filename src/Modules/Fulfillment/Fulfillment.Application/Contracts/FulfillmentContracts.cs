namespace Fulfillment.Application.Contracts;

/// <summary>
/// Resolves the single designated centralized processing department from
/// Organization data. A null result means no department is designated, and
/// processing operations must be denied.
/// </summary>
public interface IProcessingDepartmentDirectory
{
    Task<Guid?> GetProcessingDepartmentIdAsync(
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Trusted read of requisitions for the fulfillment workflow.
/// </summary>
public interface IFulfillmentRequisitionSource
{
    Task<IReadOnlyCollection<FulfillmentRequisitionSource>>
        GetApprovedRequisitionsAsync(
            CancellationToken cancellationToken = default);

    Task<FulfillmentRequisitionSource?> GetRequisitionAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);
}

public sealed record FulfillmentRequisitionSource(
    Guid RequisitionId,
    string RequisitionNumber,
    string Status,
    Guid DepartmentId,
    Guid RequestedByEmployeeId,
    DateTime RequestedAtUtc,
    string Purpose,
    IReadOnlyCollection<FulfillmentRequisitionItemSource> Items,
    Guid? ReceivedByEmployeeId = null);

public sealed record FulfillmentRequisitionItemSource(
    Guid RequisitionItemId,
    Guid InventoryItemId,
    decimal QuantityRequested,
    decimal FulfilledQuantity);

/// <summary>
/// Trusted read of the approval state used for fulfillment eligibility.
/// </summary>
public interface IFulfillmentApprovalLookup
{
    Task<IReadOnlyDictionary<Guid, FulfillmentApprovalInfo>> GetApprovalsAsync(
        IReadOnlyCollection<Guid> requisitionIds,
        CancellationToken cancellationToken = default);
}

public sealed record FulfillmentApprovalInfo(
    Guid RequisitionId,
    bool IsCompleted,
    bool IsRejected,
    DateTime? CompletedAtUtc,
    IReadOnlyCollection<FulfillmentApprovalStepInfo> Steps);

public sealed record FulfillmentApprovalStepInfo(
    int SequenceOrder,
    Guid ApproverEmployeeId,
    string Status,
    DateTime? ActedAtUtc,
    string? Comments);

/// <summary>
/// Read-only Organization data needed by fulfillment responses and receiving.
/// </summary>
public interface IFulfillmentOrganizationDirectory
{
    Task<IReadOnlyDictionary<Guid, FulfillmentDepartmentInfo>> GetDepartmentsAsync(
        IReadOnlyCollection<Guid> departmentIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, FulfillmentEmployeeInfo>> GetEmployeesAsync(
        IReadOnlyCollection<Guid> employeeIds,
        CancellationToken cancellationToken = default);
}

public sealed record FulfillmentDepartmentInfo(
    Guid DepartmentId,
    string Code,
    string Name,
    bool IsActive);

public sealed record FulfillmentEmployeeInfo(
    Guid EmployeeId,
    string EmployeeNumber,
    string FullName,
    Guid DepartmentId,
    bool IsActive);

/// <summary>
/// Inventory reads and validation needed by fulfillment. All stock changes
/// remain in the existing Warehouse issuance flow.
/// </summary>
public interface IFulfillmentInventoryService
{
    Task<IReadOnlyCollection<FulfillmentWarehouseInfo>> GetWarehousesAsync(
        CancellationToken cancellationToken = default);

    Task<FulfillmentWarehouseInfo?> GetWarehouseAsync(
        Guid warehouseId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<FulfillmentStorageLocationInfo>>
        GetStorageLocationsAsync(
            Guid warehouseId,
            CancellationToken cancellationToken = default);

    Task<FulfillmentStorageLocationInfo?> GetStorageLocationAsync(
        Guid storageLocationId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, FulfillmentInventoryItemInfo>> GetItemsAsync(
        IReadOnlyCollection<Guid> inventoryItemIds,
        CancellationToken cancellationToken = default);

    Task<FulfillmentItemAvailability> GetAvailabilityAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default);
}

public sealed record FulfillmentWarehouseInfo(
    Guid WarehouseId,
    string Code,
    string Name,
    bool IsActive);

public sealed record FulfillmentStorageLocationInfo(
    Guid StorageLocationId,
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    string Code,
    string Name,
    bool IsActive);

public sealed record FulfillmentInventoryItemInfo(
    Guid InventoryItemId,
    string StockNumber,
    string Name,
    string UnitOfMeasure,
    bool IsActive);

public sealed record FulfillmentItemAvailability(
    Guid InventoryItemId,
    decimal TotalAvailable,
    IReadOnlyCollection<FulfillmentLocationBalanceInfo> Locations);

public sealed record FulfillmentLocationBalanceInfo(
    Guid WarehouseId,
    Guid StorageLocationId,
    decimal QuantityOnHand);

/// <summary>
/// Runs the fulfillment update together with the requisition issuance and
/// inventory deduction inside one shared SQL Server transaction, under a
/// per-requisition application lock. Implemented in the API host because it
/// coordinates three module DbContexts.
/// </summary>
public interface IFulfillmentIssuanceUnitOfWork
{
    Task<T> ExecuteAsync<T>(
        Guid requisitionId,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Bridges fulfillment issuance to the existing Requisitions issuance
/// service, which remains the single stock deduction mechanism.
/// </summary>
public interface IFulfillmentIssuanceGateway
{
    Task<FulfillmentIssuanceResult> IssueAsync(
        Guid requisitionId,
        Guid issuedByEmployeeId,
        Guid requestId,
        IReadOnlyCollection<FulfillmentIssuanceLineRequest> lines,
        string? remarks,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<FulfillmentIssuanceHistoryItem>> GetHistoryAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);
}

public sealed record FulfillmentIssuanceLineRequest(
    Guid RequisitionItemId,
    Guid StorageLocationId,
    decimal QuantityIssued);

public sealed record FulfillmentIssuanceResult(
    Guid IssuanceId,
    string IssuanceNumber,
    Guid RequisitionId,
    DateTime IssuedAtUtc,
    string Status,
    IReadOnlyCollection<FulfillmentIssuanceResultLine> Lines);

public sealed record FulfillmentIssuanceResultLine(
    Guid RequisitionItemId,
    Guid InventoryItemId,
    Guid StorageLocationId,
    decimal QuantityIssued);

public sealed record FulfillmentIssuanceHistoryItem(
    Guid IssuanceId,
    string IssuanceNumber,
    DateTime IssuedAtUtc,
    string Status,
    string? Remarks,
    Guid? IssuedByEmployeeId,
    IReadOnlyCollection<FulfillmentIssuanceResultLine> Lines);

/// <summary>
/// Trusted, read-only delivery progress needed by the fulfillment dashboard.
/// Implemented in the API host over Delivery data so Fulfillment never touches
/// another module's DbContext.
/// </summary>
public interface IFulfillmentDeliveryLookup
{
    Task<IReadOnlyCollection<FulfillmentDeliveryProgress>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<FulfillmentDeliveryProgress>>
        GetByRequisitionIdsAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default);
}

public sealed record FulfillmentDeliveryProgress(
    Guid DeliveryId,
    Guid RequisitionId,
    string DeliveryNumber,
    string Status,
    DateTime CreatedAtUtc,
    DateTime? ReadyForDispatchAtUtc,
    DateTime? DispatchedAtUtc);
