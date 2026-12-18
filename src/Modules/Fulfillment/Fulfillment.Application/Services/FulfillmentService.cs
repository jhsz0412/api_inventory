using BuildingBlocks.Application.Security;
using Fulfillment.Application.Contracts;
using Fulfillment.Application.DTOs;
using Fulfillment.Application.Exceptions;
using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;

namespace Fulfillment.Application.Services;

/// <summary>
/// Implements the centralized fulfillment workflow. The processing
/// department membership check and the functional permission together decide
/// access. The existing Requisitions issuance service remains the only stock
/// deduction mechanism; preparation and verification never touch stock.
/// </summary>
public sealed class FulfillmentService : IFulfillmentService
{
    private static readonly string[] EligibleRequisitionStatuses =
        ["Approved", "FulfillmentInProgress"];

    private readonly IFulfillmentRepository _repository;
    private readonly IProcessingDepartmentDirectory _processingDepartmentDirectory;
    private readonly IFulfillmentRequisitionSource _requisitionSource;
    private readonly IFulfillmentApprovalLookup _approvalLookup;
    private readonly IFulfillmentOrganizationDirectory _organizationDirectory;
    private readonly IFulfillmentInventoryService _inventoryService;
    private readonly IFulfillmentIssuanceGateway _issuanceGateway;
    private readonly IFulfillmentIssuanceUnitOfWork _issuanceUnitOfWork;
    private readonly IFulfillmentDeliveryLookup _deliveryLookup;
    private readonly IAccessContextProvider _accessContextProvider;

    public FulfillmentService(
        IFulfillmentRepository repository,
        IProcessingDepartmentDirectory processingDepartmentDirectory,
        IFulfillmentRequisitionSource requisitionSource,
        IFulfillmentApprovalLookup approvalLookup,
        IFulfillmentOrganizationDirectory organizationDirectory,
        IFulfillmentInventoryService inventoryService,
        IFulfillmentIssuanceGateway issuanceGateway,
        IFulfillmentIssuanceUnitOfWork issuanceUnitOfWork,
        IFulfillmentDeliveryLookup deliveryLookup,
        IAccessContextProvider accessContextProvider)
    {
        _repository = repository;
        _processingDepartmentDirectory = processingDepartmentDirectory;
        _requisitionSource = requisitionSource;
        _approvalLookup = approvalLookup;
        _organizationDirectory = organizationDirectory;
        _inventoryService = inventoryService;
        _issuanceGateway = issuanceGateway;
        _issuanceUnitOfWork = issuanceUnitOfWork;
        _deliveryLookup = deliveryLookup;
        _accessContextProvider = accessContextProvider;
    }

    public async Task<IReadOnlyCollection<FulfillmentQueueItemResponse>>
        GetQueueAsync(CancellationToken cancellationToken = default)
    {
        await RequireProcessingEmployeeAsync("fulfillment.read", cancellationToken);

        var requisitions = await _requisitionSource.GetApprovedRequisitionsAsync(
            cancellationToken);

        var eligible = requisitions
            .Where(requisition =>
                EligibleRequisitionStatuses.Contains(
                    requisition.Status,
                    StringComparer.OrdinalIgnoreCase))
            .ToArray();

        if (eligible.Length == 0)
            return [];

        var requisitionIds = eligible
            .Select(requisition => requisition.RequisitionId)
            .ToArray();

        var approvals = await _approvalLookup.GetApprovalsAsync(
            requisitionIds,
            cancellationToken);

        var records = await _repository.GetByRequisitionIdsAsync(
            requisitionIds,
            cancellationToken);

        var recordsByRequisition = records
            .GroupBy(record => record.RequisitionId)
            .ToDictionary(group => group.Key, group => group.First());

        var qualified = new List<(FulfillmentRequisitionSource Requisition,
            FulfillmentApprovalInfo Approval, FulfillmentRecord? Record)>();

        foreach (var requisition in eligible)
        {
            if (!approvals.TryGetValue(requisition.RequisitionId, out var approval))
                continue;

            if (!approval.IsCompleted || approval.IsRejected ||
                !approval.CompletedAtUtc.HasValue)
            {
                continue;
            }

            if (requisition.Items.Count == 0)
                continue;

            recordsByRequisition.TryGetValue(
                requisition.RequisitionId,
                out var record);

            if (record is not null &&
                record.Status is FulfillmentStatus.Completed
                    or FulfillmentStatus.Cancelled)
            {
                continue;
            }

            qualified.Add((requisition, approval, record));
        }

        if (qualified.Count == 0)
            return [];

        var departmentIds = qualified
            .Select(entry => entry.Requisition.DepartmentId)
            .Distinct()
            .ToArray();

        var employeeIds = qualified
            .Select(entry => entry.Requisition.RequestedByEmployeeId)
            .Concat(qualified
                .Select(entry => entry.Record?.AcceptedByEmployeeId)
                .Where(id => id.HasValue)
                .Select(id => id!.Value))
            .Distinct()
            .ToArray();

        // The organization adapter uses one scoped DbContext, so the two
        // lookups run one after another.
        var departments = await _organizationDirectory.GetDepartmentsAsync(
            departmentIds,
            cancellationToken);

        var employees = await _organizationDirectory.GetEmployeesAsync(
            employeeIds,
            cancellationToken);

        return qualified
            .Select(entry =>
            {
                var requisition = entry.Requisition;
                var record = entry.Record;
                var department = departments.GetValueOrDefault(requisition.DepartmentId);
                var requester = employees.GetValueOrDefault(
                    requisition.RequestedByEmployeeId);

                Guid? acceptedBy = record?.AcceptedByEmployeeId;
                var acceptedByName = acceptedBy.HasValue
                    ? employees.GetValueOrDefault(acceptedBy.Value)?.FullName
                    : null;

                var items = record?.Items;

                return new FulfillmentQueueItemResponse(
                    requisition.RequisitionId,
                    requisition.RequisitionNumber,
                    requisition.DepartmentId,
                    department?.Code,
                    department?.Name,
                    requisition.RequestedByEmployeeId,
                    requester?.FullName,
                    requisition.RequestedAtUtc,
                    entry.Approval.CompletedAtUtc!.Value,
                    requisition.Items.Count,
                    record?.Status.ToString() ?? "Pending",
                    record?.Id,
                    acceptedBy,
                    acceptedByName,
                    record?.AcceptedAtUtc,
                    acceptedBy,
                    acceptedByName,
                    items?.Count(item => item.PreparedQuantity > 0) ?? 0,
                    items?.Count(item =>
                        item.PreparedQuantity >= item.ApprovedQuantity) ?? 0,
                    items?.Sum(item => item.PreparedQuantity) ?? 0m,
                    items?.Sum(item => item.ApprovedQuantity)
                        ?? requisition.Items.Sum(item => item.QuantityRequested));
            })
            // FIFO across all requesting departments by the final approval
            // timestamp. The requisition id is a deterministic tie-breaker.
            .OrderBy(row => row.FinalApprovedAtUtc)
            .ThenBy(row => row.RequisitionId)
            .ToArray();
    }

    public async Task<FulfillmentDashboardResponse> GetDashboardAsync(
        CancellationToken cancellationToken = default)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);

        if (access is null)
            throw new UnauthorizedAccessException(
                "You do not have access to the fulfillment dashboard.");

        // Global access receives global operational statistics only.
        if (access.HasGlobalAccess)
        {
            return await BuildOperationsDashboardAsync(
                "Global",
                departmentId: null,
                cancellationToken);
        }

        if (access.DepartmentId is not Guid departmentId)
            throw new UnauthorizedAccessException(
                "You do not have access to the fulfillment dashboard.");

        var processingDepartmentId =
            await _processingDepartmentDirectory.GetProcessingDepartmentIdAsync(
                cancellationToken);

        // The designated processing department receives operational statistics.
        if (processingDepartmentId.HasValue &&
            processingDepartmentId.Value == departmentId)
        {
            return await BuildOperationsDashboardAsync(
                "ProcessingDepartment",
                departmentId,
                cancellationToken);
        }

        // Every other department is a requesting department and receives only
        // its own requisition and delivery progress.
        return await BuildRequestingDashboardAsync(
            departmentId,
            cancellationToken);
    }

    private async Task<FulfillmentDashboardResponse>
        BuildOperationsDashboardAsync(
            string accessScope,
            Guid? departmentId,
            CancellationToken cancellationToken)
    {
        var requisitions = await _requisitionSource.GetApprovedRequisitionsAsync(
            cancellationToken);
        var records = await _repository.GetAllAsync(cancellationToken);
        var deliveries = await _deliveryLookup.GetAllAsync(cancellationToken);

        var recordsByRequisition = records
            .GroupBy(record => record.RequisitionId)
            .ToDictionary(group => group.Key, group => group.First());

        var requisitionIds = requisitions
            .Select(requisition => requisition.RequisitionId)
            .Distinct()
            .ToArray();

        IReadOnlyDictionary<Guid, FulfillmentApprovalInfo> approvals =
            requisitionIds.Length == 0
                ? new Dictionary<Guid, FulfillmentApprovalInfo>()
                : await _approvalLookup.GetApprovalsAsync(
                    requisitionIds,
                    cancellationToken);

        var pendingAcceptance = 0;

        foreach (var requisition in requisitions)
        {
            if (!approvals.TryGetValue(requisition.RequisitionId, out var approval))
                continue;

            if (!approval.IsCompleted || approval.IsRejected ||
                !approval.CompletedAtUtc.HasValue)
            {
                continue;
            }

            if (requisition.Items.Count == 0)
                continue;

            if (recordsByRequisition.ContainsKey(requisition.RequisitionId))
                continue;

            pendingAcceptance++;
        }

        var activeRecords = records
            .Where(record => record.Status is not (
                FulfillmentStatus.Completed or FulfillmentStatus.Cancelled))
            .ToArray();

        var inProgress = activeRecords.Length;
        var onHold = activeRecords.Count(
            record => record.Status == FulfillmentStatus.OnHold);
        var completedRequisitions = records.Count(
            record => record.Status == FulfillmentStatus.Completed);

        var preparingDeliveries = deliveries.Count(
            delivery => string.Equals(
                delivery.Status, "Preparing", StringComparison.OrdinalIgnoreCase));
        var readyDeliveries = deliveries.Count(
            delivery => string.Equals(
                delivery.Status,
                "ReadyForDispatch",
                StringComparison.OrdinalIgnoreCase));
        var dispatchedDeliveries = deliveries.Count(
            delivery => string.Equals(
                delivery.Status,
                "Dispatched",
                StringComparison.OrdinalIgnoreCase));

        return new FulfillmentDashboardResponse(
            accessScope,
            departmentId,
            new FulfillmentDashboardSummaryResponse(
                OpenRequisitions: pendingAcceptance + inProgress,
                CompletedRequisitions: completedRequisitions,
                OpenDeliveries: preparingDeliveries + readyDeliveries,
                DispatchedDeliveries: dispatchedDeliveries),
            Requisitions: [],
            Deliveries: [],
            Operations: new FulfillmentDashboardOperationsResponse(
                PendingAcceptance: pendingAcceptance,
                InProgress: inProgress,
                OnHold: onHold,
                PreparingDeliveries: preparingDeliveries,
                ReadyForDispatchDeliveries: readyDeliveries,
                DispatchedDeliveries: dispatchedDeliveries));
    }

    private async Task<FulfillmentDashboardResponse>
        BuildRequestingDashboardAsync(
            Guid departmentId,
            CancellationToken cancellationToken)
    {
        var requisitions = (await _requisitionSource.GetApprovedRequisitionsAsync(
                cancellationToken))
            .Where(requisition => requisition.DepartmentId == departmentId)
            .ToArray();

        var records = (await _repository.GetAllAsync(cancellationToken))
            .Where(record => record.RequestingDepartmentId == departmentId)
            .ToArray();

        var recordsByRequisition = records
            .GroupBy(record => record.RequisitionId)
            .ToDictionary(group => group.Key, group => group.First());

        var requisitionIds = requisitions
            .Select(requisition => requisition.RequisitionId)
            .Distinct()
            .ToArray();

        IReadOnlyDictionary<Guid, FulfillmentApprovalInfo> approvals =
            requisitionIds.Length == 0
                ? new Dictionary<Guid, FulfillmentApprovalInfo>()
                : await _approvalLookup.GetApprovalsAsync(
                    requisitionIds,
                    cancellationToken);

        var eligibleRequisitions = requisitions
            .Where(requisition =>
                approvals.TryGetValue(requisition.RequisitionId, out var approval) &&
                approval.IsCompleted &&
                !approval.IsRejected &&
                approval.CompletedAtUtc.HasValue)
            .GroupBy(requisition => requisition.RequisitionId)
            .ToDictionary(group => group.Key, group => group.First());

        var scopedRequisitionIds = eligibleRequisitions.Keys
            .Concat(recordsByRequisition.Keys)
            .Distinct()
            .ToArray();

        IReadOnlyCollection<FulfillmentDeliveryProgress> deliveries =
            scopedRequisitionIds.Length == 0
                ? []
                : await _deliveryLookup.GetByRequisitionIdsAsync(
                    scopedRequisitionIds,
                    cancellationToken);

        var progress = new List<FulfillmentDashboardRequisitionProgressResponse>();

        foreach (var requisitionId in scopedRequisitionIds)
        {
            eligibleRequisitions.TryGetValue(requisitionId, out var requisition);
            recordsByRequisition.TryGetValue(requisitionId, out var record);

            FulfillmentApprovalInfo? approval = null;

            if (requisition is not null)
                approvals.TryGetValue(requisitionId, out approval);

            var approvedQuantity = record is not null
                ? record.Items.Sum(item => item.ApprovedQuantity)
                : requisition?.Items.Sum(item => item.QuantityRequested) ?? 0m;
            var issuedQuantity = record is not null
                ? record.Items.Sum(item => item.IssuedQuantity)
                : requisition?.Items.Sum(item => item.FulfilledQuantity) ?? 0m;
            var receivedQuantity = record?.Items.Sum(item => item.ReceivedQuantity) ?? 0m;

            progress.Add(new FulfillmentDashboardRequisitionProgressResponse(
                requisitionId,
                record?.RequisitionNumber
                    ?? requisition?.RequisitionNumber
                    ?? string.Empty,
                record?.Status.ToString() ?? "Pending",
                record?.FinalApprovedAtUtc ?? approval?.CompletedAtUtc,
                record?.Items.Count ?? requisition?.Items.Count ?? 0,
                approvedQuantity,
                issuedQuantity,
                receivedQuantity));
        }

        var requisitionProgress = progress
            .OrderByDescending(row => row.FinalApprovedAtUtc)
            .ThenBy(row => row.RequisitionNumber, StringComparer.Ordinal)
            .ToArray();

        var scopedRequisitionIdSet = scopedRequisitionIds.ToHashSet();

        var deliveryProgress = deliveries
            .Where(delivery => scopedRequisitionIdSet.Contains(delivery.RequisitionId))
            .OrderByDescending(delivery => delivery.CreatedAtUtc)
            .ThenBy(delivery => delivery.DeliveryNumber, StringComparer.Ordinal)
            .Select(delivery => new FulfillmentDashboardDeliveryProgressResponse(
                delivery.DeliveryId,
                delivery.RequisitionId,
                delivery.DeliveryNumber,
                delivery.Status,
                delivery.CreatedAtUtc,
                delivery.ReadyForDispatchAtUtc,
                delivery.DispatchedAtUtc))
            .ToArray();

        var openRequisitions = requisitionProgress.Count(row =>
            !string.Equals(
                row.FulfillmentStatus,
                nameof(FulfillmentStatus.Completed),
                StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(
                row.FulfillmentStatus,
                nameof(FulfillmentStatus.Cancelled),
                StringComparison.OrdinalIgnoreCase));

        var completedRequisitions = requisitionProgress.Count(row =>
            string.Equals(
                row.FulfillmentStatus,
                nameof(FulfillmentStatus.Completed),
                StringComparison.OrdinalIgnoreCase));

        var preparingDeliveries = deliveryProgress.Count(delivery =>
            string.Equals(
                delivery.Status, "Preparing", StringComparison.OrdinalIgnoreCase));
        var readyDeliveries = deliveryProgress.Count(delivery =>
            string.Equals(
                delivery.Status,
                "ReadyForDispatch",
                StringComparison.OrdinalIgnoreCase));
        var dispatchedDeliveries = deliveryProgress.Count(delivery =>
            string.Equals(
                delivery.Status, "Dispatched", StringComparison.OrdinalIgnoreCase));

        return new FulfillmentDashboardResponse(
            "RequestingDepartment",
            departmentId,
            new FulfillmentDashboardSummaryResponse(
                OpenRequisitions: openRequisitions,
                CompletedRequisitions: completedRequisitions,
                OpenDeliveries: preparingDeliveries + readyDeliveries,
                DispatchedDeliveries: dispatchedDeliveries),
            Requisitions: requisitionProgress,
            Deliveries: deliveryProgress,
            Operations: null);
    }

    public async Task<FulfillmentDetailsResponse?> GetByIdAsync(
        Guid fulfillmentId,
        CancellationToken cancellationToken = default)
    {
        if (fulfillmentId == Guid.Empty)
            throw new ArgumentException("Fulfillment ID is required.", nameof(fulfillmentId));

        await RequireProcessingEmployeeAsync("fulfillment.read", cancellationToken);

        var record = await _repository.GetByIdAsync(
            fulfillmentId,
            cancellationToken);

        if (record is null)
            return null;

        return await BuildDetailsAsync(record, cancellationToken);
    }

    public async Task<FulfillmentDetailsResponse?> GetByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
                if (requisitionId == Guid.Empty)
            throw new ArgumentException("Requisition ID is required.", nameof(requisitionId));

        await RequireProcessingEmployeeAsync("fulfillment.read", cancellationToken);

        var record = await _repository.GetByRequisitionIdAsync(
            requisitionId,
            cancellationToken);

        if (record is null)
            return null;

        return await BuildDetailsAsync(record, cancellationToken);
    }

    public async Task<FulfillmentDetailsResponse> AcceptAsync(
        Guid requisitionId,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        var processingDepartmentId =
            await RequireProcessingEmployeeAsync("fulfillment.accept", cancellationToken);

        if (requisitionId == Guid.Empty)
            throw new ArgumentException(
                "Requisition ID is required.",
                nameof(requisitionId));

        if (employeeId == Guid.Empty)
            throw new ArgumentException(
                "The accepting employee is required.",
                nameof(employeeId));

        var requisition = await _requisitionSource.GetRequisitionAsync(
            requisitionId,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Requisition '{requisitionId}' was not found.");

        if (!string.Equals(
                requisition.Status,
                "Approved",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Only a fully approved requisition that has not started " +
                "fulfillment can be accepted. Current status: " +
                $"'{requisition.Status}'.");
        }

        if (requisition.Items.Count == 0)
            throw new InvalidOperationException(
                "The requisition has no items to fulfill.");

        if (requisition.Items.Any(item => item.FulfilledQuantity > 0))
            throw new InvalidOperationException(
                "The requisition already has issued quantities and cannot " +
                "enter the fulfillment queue.");

        var approvals = await _approvalLookup.GetApprovalsAsync(
            [requisitionId],
            cancellationToken);

        if (!approvals.TryGetValue(requisitionId, out var approval) ||
            !approval.IsCompleted ||
            approval.IsRejected ||
            !approval.CompletedAtUtc.HasValue)
        {
            throw new InvalidOperationException(
                "The requisition is not fully approved and is not eligible " +
                "for fulfillment.");
        }

        var existing = await _repository.GetByRequisitionIdAsync(
            requisitionId,
            cancellationToken);

        if (existing is not null)
            throw new InvalidOperationException(
                "A fulfillment record already exists for this requisition.");

        var record = new FulfillmentRecord(
            requisition.RequisitionId,
            requisition.RequisitionNumber,
            requisition.DepartmentId,
            requisition.RequestedByEmployeeId,
            processingDepartmentId,
            approval.CompletedAtUtc.Value,
            employeeId,
            requisition.Items.Select(item => (
                item.RequisitionItemId,
                item.InventoryItemId,
                item.QuantityRequested)));

        record.AddEvent(new FulfillmentEvent(
            record.Id,
            record.RequisitionId,
            FulfillmentEventType.FulfillmentCreated,
            employeeId,
            processingDepartmentId,
            remarks: "Fulfillment record created from the centralized queue."));

        record.AddEvent(new FulfillmentEvent(
            record.Id,
            record.RequisitionId,
            FulfillmentEventType.FulfillmentAccepted,
            employeeId,
            processingDepartmentId,
            remarks: "Requisition accepted for centralized processing."));

        await _repository.AddAsync(record, cancellationToken);

        try
        {
            await _repository.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (IsDuplicateKeyException(exception))
        {
            // The unique index on RequisitionId protects against concurrent
            // acceptance. Report the duplicate instead of creating a second
            // record.
            throw new InvalidOperationException(
                "A fulfillment record already exists for this requisition.");
        }

        return await BuildDetailsAsync(record, cancellationToken);
    }

    public async Task<FulfillmentDetailsResponse> AllocateAsync(
        Guid fulfillmentId,
        Guid requisitionItemId,
        AllocateFulfillmentItemRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        var processingDepartmentId =
            await RequireProcessingEmployeeAsync("fulfillment.prepare", cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        if (request.Quantity <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(request.Quantity),
                "Allocated quantity must be greater than zero.");

        var record = await GetRecordForUpdateAsync(
            fulfillmentId,
            cancellationToken);

        var item = record.GetItem(requisitionItemId);

        if (request.Quantity > item.RemainingToAllocateQuantity)
        {
            throw new InvalidOperationException(
                $"Allocated quantity {request.Quantity} cannot exceed the " +
                $"remaining approved quantity " +
                $"{item.RemainingToAllocateQuantity}.");
        }

        var previousAllocated = item.AllocatedQuantity;
        var wasVerified = record.VerifiedAtUtc.HasValue;

        item = record.AllocateItem(requisitionItemId, request.Quantity);

        record.AddEvent(new FulfillmentEvent(
            record.Id,
            record.RequisitionId,
            FulfillmentEventType.ItemAllocated,
            employeeId,
            processingDepartmentId,
            item.RequisitionItemId,
            item.InventoryItemId,
            previousAllocated,
            item.AllocatedQuantity,
            remarks: request.Remarks ??
                "Allocated quantity recorded. Inventory stock is not deducted."));

        if (wasVerified)
        {
            record.AddEvent(new FulfillmentEvent(
                record.Id,
                record.RequisitionId,
                FulfillmentEventType.VerificationInvalidated,
                employeeId,
                processingDepartmentId,
                item.RequisitionItemId,
                item.InventoryItemId,
                remarks: "Verification invalidated because allocation changed. " +
                    "Re-verification is required before issuance."));
        }

        await _repository.SaveChangesAsync(cancellationToken);

        return await BuildDetailsAsync(record, cancellationToken);
    }

    public async Task<FulfillmentDetailsResponse> PrepareAsync(
        Guid fulfillmentId,
        Guid requisitionItemId,
        PrepareFulfillmentItemRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        var processingDepartmentId =
            await RequireProcessingEmployeeAsync("fulfillment.prepare", cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        if (request.WarehouseId == Guid.Empty)
            throw new ArgumentException("Warehouse is required.", nameof(request));

        if (request.StorageLocationId == Guid.Empty)
            throw new ArgumentException(
                "Storage location is required.",
                nameof(request));

        if (request.Quantity <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(request.Quantity),
                "Prepared quantity must be greater than zero.");

        var record = await GetRecordForUpdateAsync(fulfillmentId, cancellationToken);

        var item = record.GetItem(requisitionItemId);

        if (request.Quantity > item.RemainingToPrepareQuantity)
            throw new InvalidOperationException(
                $"Prepared quantity {request.Quantity} exceeds the remaining " +
                $"allocated quantity {item.RemainingToPrepareQuantity}.");

        var warehouse = await _inventoryService.GetWarehouseAsync(
            request.WarehouseId,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Warehouse '{request.WarehouseId}' was not found.");

        if (!warehouse.IsActive)
            throw new InvalidOperationException(
                $"Warehouse '{warehouse.Code}' is inactive and cannot be used.");

        var location = await _inventoryService.GetStorageLocationAsync(
            request.StorageLocationId,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Storage location '{request.StorageLocationId}' was not found.");

        if (!location.IsActive)
            throw new InvalidOperationException(
                $"Storage location '{location.Code}' is inactive and cannot be used.");

        if (location.WarehouseId != request.WarehouseId)
            throw new InvalidOperationException(
                "The selected storage location does not belong to the selected warehouse.");

        var availability = await _inventoryService.GetAvailabilityAsync(
            item.InventoryItemId,
            cancellationToken);

        var locationAvailable = availability.Locations
            .Where(balance => balance.StorageLocationId == request.StorageLocationId)
            .Sum(balance => balance.QuantityOnHand);

        // Stock is not deducted during preparation, so previously picked
        // quantities that are not yet issued still reserve stock at the
        // selected location.
        var pendingAtLocation = item.StorageLocationId == request.StorageLocationId
            ? item.PreparedNotIssuedQuantity
            : 0m;

        if (pendingAtLocation + request.Quantity > locationAvailable)
        {
            throw new InvalidOperationException(
                $"Insufficient available stock at storage location " +
                $"'{location.Code}'. Requested: {request.Quantity}, " +
                $"Pending: {pendingAtLocation}, " +
                $"Available: {locationAvailable}.");
        }

        var previousPrepared = item.PreparedQuantity;
        var wasVerified = record.VerifiedAtUtc.HasValue;

        if (!record.Events.Any(evt =>
                evt.EventType is FulfillmentEventType.PreparationStarted
                    or FulfillmentEventType.ItemPicked
                    or FulfillmentEventType.ItemPrepared
                    or FulfillmentEventType.PreparationQuantityUpdated))
        {
            record.AddEvent(new FulfillmentEvent(
                record.Id,
                record.RequisitionId,
                FulfillmentEventType.PreparationStarted,
                employeeId,
                processingDepartmentId,
                remarks: "Preparation started."));
        }

        var pickingRecord = record.PrepareItem(
            requisitionItemId,
            request.Quantity,
            request.WarehouseId,
            request.StorageLocationId,
            employeeId,
            request.Remarks);

        item = record.GetItem(requisitionItemId);

        record.AddEvent(new FulfillmentEvent(
            record.Id,
            record.RequisitionId,
            FulfillmentEventType.ItemPicked,
            employeeId,
            processingDepartmentId,
            item.RequisitionItemId,
            item.InventoryItemId,
            previousPrepared,
            item.PreparedQuantity,
            remarks: pickingRecord.Remarks ??
                "Item picked and preparation recorded. Inventory stock is not deducted."));

        // A shortage exists only when allocated quantity still waits to be
        // prepared and the selected location cannot cover it. Preparing only
        // part of the approved quantity is not a shortage by itself.
        var remainingAllocated = item.RemainingToPrepareQuantity;
        var remainingAvailableAtLocation = Math.Max(
            0m,
            locationAvailable - item.PreparedNotIssuedQuantity);

        if (remainingAllocated > 0 &&
            remainingAvailableAtLocation < remainingAllocated)
        {
            record.AddEvent(new FulfillmentEvent(
                record.Id,
                record.RequisitionId,
                FulfillmentEventType.StockShortageIdentified,
                employeeId,
                processingDepartmentId,
                item.RequisitionItemId,
                item.InventoryItemId,
                remainingAllocated,
                remainingAvailableAtLocation,
                remarks: $"Allocated quantity {remainingAllocated} remains " +
                    $"unprepared, but only {remainingAvailableAtLocation} is " +
                    $"available at storage location '{location.Code}'."));
        }

        if (wasVerified)
        {
            record.AddEvent(new FulfillmentEvent(
                record.Id,
                record.RequisitionId,
                FulfillmentEventType.VerificationInvalidated,
                employeeId,
                processingDepartmentId,
                item.RequisitionItemId,
                item.InventoryItemId,
                remarks: "Verification invalidated because preparation changed. " +
                    "Re-verification is required before issuance."));
        }

        await _repository.SaveChangesAsync(cancellationToken);

        return await BuildDetailsAsync(record, cancellationToken);
    }

    public async Task<FulfillmentDetailsResponse> CreatePackageAsync(
        Guid fulfillmentId,
        CreateFulfillmentPackageRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        var processingDepartmentId =
            await RequireProcessingEmployeeAsync("fulfillment.prepare", cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        if (request.RequestId == Guid.Empty)
            throw new ArgumentException(
                "A request idempotency identifier is required.",
                nameof(request));

        if (request.Items is null || request.Items.Count == 0)
            throw new ArgumentException(
                "A package must contain at least one item quantity.",
                nameof(request));

        if (request.Items.Any(item =>
                item.RequisitionItemId == Guid.Empty))
        {
            throw new ArgumentException(
                "Every package item must reference a requisition item.",
                nameof(request));
        }

        if (request.Items.Any(item => item.QuantityPacked <= 0))
            throw new ArgumentOutOfRangeException(
                nameof(request),
                "Every packed quantity must be greater than zero.");

        if (request.Items
                .Select(item => item.RequisitionItemId)
                .Distinct()
                .Count() != request.Items.Count)
        {
            throw new InvalidOperationException(
                "A requisition item cannot appear more than once in a package.");
        }

        var record = await GetRecordForUpdateAsync(
            fulfillmentId,
            cancellationToken);

        var existing = record.Packages.FirstOrDefault(package =>
            package.RequestId == request.RequestId);

        if (existing is not null)
        {
            EnsurePackageReplayMatches(existing, request);
            return await BuildDetailsAsync(record, cancellationToken);
        }

        foreach (var requested in request.Items)
        {
            var item = record.GetItem(requested.RequisitionItemId);

            if (requested.QuantityPacked > item.RemainingToPackQuantity)
            {
                throw new InvalidOperationException(
                    $"Packed quantity {requested.QuantityPacked} cannot exceed " +
                    $"the prepared quantity waiting to be packed " +
                    $"{item.RemainingToPackQuantity}.");
            }
        }

        var packageNumber = string.IsNullOrWhiteSpace(request.PackageNumber)
            ? $"PKG-{record.Packages.Count + 1:000}"
            : request.PackageNumber.Trim();

        if (packageNumber.Length > 40)
            throw new ArgumentException(
                "Package number cannot exceed 40 characters.",
                nameof(request));

        var previousPacked = request.Items.ToDictionary(
            item => item.RequisitionItemId,
            item => record.GetItem(item.RequisitionItemId).PackedQuantity);
        var wasVerified = record.VerifiedAtUtc.HasValue;

        var quantities = request.Items.ToDictionary(
            item => item.RequisitionItemId,
            item => item.QuantityPacked);

        var package = record.CreatePackage(
            request.RequestId,
            packageNumber,
            employeeId,
            quantities,
            request.Remarks);

        record.AddEvent(new FulfillmentEvent(
            record.Id,
            record.RequisitionId,
            FulfillmentEventType.PackageCreated,
            employeeId,
            processingDepartmentId,
            referenceNumber: package.PackageNumber,
            remarks: $"Package {package.PackageNumber} created with " +
                $"{package.Items.Count} item(s). Inventory stock is not deducted."));

        foreach (var packageItem in package.Items)
        {
            var item = record.GetItem(packageItem.RequisitionItemId);

            record.AddEvent(new FulfillmentEvent(
                record.Id,
                record.RequisitionId,
                FulfillmentEventType.ItemPacked,
                employeeId,
                processingDepartmentId,
                item.RequisitionItemId,
                item.InventoryItemId,
                previousPacked[item.RequisitionItemId],
                item.PackedQuantity,
                package.PackageNumber,
                request.Remarks ??
                    "Packed quantity recorded. Inventory stock is not deducted."));
        }

        if (wasVerified)
        {
            record.AddEvent(new FulfillmentEvent(
                record.Id,
                record.RequisitionId,
                FulfillmentEventType.VerificationInvalidated,
                employeeId,
                processingDepartmentId,
                referenceNumber: package.PackageNumber,
                remarks: "Verification invalidated because package content " +
                    "changed. Re-verification is required before issuance."));
        }

        try
        {
            await _repository.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (IsDuplicateKeyException(exception))
        {
            // Another request may have committed the same package request
            // first. Reload the committed state and replay or report conflict.
            var reloaded = await _repository.ReloadByIdAsync(
                fulfillmentId,
                cancellationToken);
            var committed = reloaded?.Packages.FirstOrDefault(package =>
                package.RequestId == request.RequestId);

            if (reloaded is null || committed is null)
                throw;

            EnsurePackageReplayMatches(committed, request);
            return await BuildDetailsAsync(reloaded, cancellationToken);
        }

        return await BuildDetailsAsync(record, cancellationToken);
    }

    public async Task<FulfillmentDetailsResponse> VerifyAsync(
        Guid fulfillmentId,
        VerifyFulfillmentRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        var processingDepartmentId =
            await RequireProcessingEmployeeAsync("fulfillment.verify", cancellationToken);

        var record = await GetRecordForUpdateAsync(fulfillmentId, cancellationToken);

        record.MarkVerified(employeeId);

        record.AddEvent(new FulfillmentEvent(
            record.Id,
            record.RequisitionId,
            FulfillmentEventType.ItemsVerified,
            employeeId,
            processingDepartmentId,
            remarks: request?.Remarks ?? "Packed items verified."));

        await _repository.SaveChangesAsync(cancellationToken);

        return await BuildDetailsAsync(record, cancellationToken);
    }

    public async Task<FulfillmentDetailsResponse> IssueAsync(
        Guid fulfillmentId,
        IssueFulfillmentRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        var processingDepartmentId =
            await RequireProcessingEmployeeAsync("fulfillment.issue", cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        if (request.RequestId == Guid.Empty)
            throw new ArgumentException(
                "A request idempotency identifier is required.",
                nameof(request));

        if (request.Items is null || request.Items.Count == 0)
            throw new ArgumentException(
                "At least one issuance item is required.",
                nameof(request));

        if (request.Items.Any(item => item.RequisitionItemId == Guid.Empty))
            throw new ArgumentException(
                "Every issuance item must reference a requisition item.",
                nameof(request));

        if (request.Items.Any(item => item.QuantityIssued <= 0))
            throw new ArgumentOutOfRangeException(
                nameof(request),
                "Every issued quantity must be greater than zero.");

        if (request.Items.Select(item => item.RequisitionItemId).Distinct().Count()
            != request.Items.Count)
        {
            throw new InvalidOperationException(
                "A requisition item cannot appear more than once in an issuance.");
        }

        // Only the requisition identifier is read before the lock. All
        // fulfillment quantities and status checks are repeated after the
        // lock is held inside the shared transaction.
        var requisitionId = await _repository.GetRequisitionIdByIdAsync(
            fulfillmentId,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Fulfillment '{fulfillmentId}' was not found.");

        var record = await _issuanceUnitOfWork.ExecuteAsync(
            requisitionId,
            token => IssueWithinTransactionAsync(
                fulfillmentId,
                request,
                employeeId,
                processingDepartmentId,
                token),
            cancellationToken);

        return await BuildDetailsAsync(record, cancellationToken);
    }

    private async Task<FulfillmentRecord> IssueWithinTransactionAsync(
        Guid fulfillmentId,
        IssueFulfillmentRequest request,
        Guid employeeId,
        Guid processingDepartmentId,
        CancellationToken cancellationToken)
    {
        var record = await GetRecordForUpdateAsync(fulfillmentId, cancellationToken);

        var requestReference = request.RequestId.ToString("D");

        // Idempotent replay: the same request already updated this record.
        if (record.Events.Any(evt =>
                evt.EventType == FulfillmentEventType.InventoryIssued &&
                string.Equals(
                    evt.ReferenceNumber,
                    requestReference,
                    StringComparison.OrdinalIgnoreCase)))
        {
            return record;
        }

        record.EnsureCanIssue();

        var lines = new List<FulfillmentIssuanceLineRequest>();

        foreach (var requested in request.Items)
        {
            var item = record.GetItem(requested.RequisitionItemId);

            if (item.StorageLocationId is null)
                throw new InvalidOperationException(
                    "The item has no prepared storage location.");

            if (requested.QuantityIssued > item.PackedNotIssuedQuantity)
                throw new InvalidOperationException(
                    $"Issued quantity {requested.QuantityIssued} cannot exceed " +
                    $"the verified packed quantity waiting for release " +
                    $"{item.PackedNotIssuedQuantity}.");

            lines.Add(new FulfillmentIssuanceLineRequest(
                item.RequisitionItemId,
                item.StorageLocationId.Value,
                requested.QuantityIssued));
        }

        // The existing Requisitions issuance service performs validation,
        // idempotency, and the single stock deduction. Its unit of work joins
        // this transaction instead of committing separately.
        var issuance = await _issuanceGateway.IssueAsync(
            record.RequisitionId,
            employeeId,
            request.RequestId,
            lines,
            request.Remarks,
            cancellationToken);

        var previousIssued = lines.ToDictionary(
            line => line.RequisitionItemId,
            line => record.GetItem(line.RequisitionItemId).IssuedQuantity);

        record.RecordIssued(lines.ToDictionary(
            line => line.RequisitionItemId,
            line => line.QuantityIssued));

        foreach (var line in lines)
        {
            var item = record.GetItem(line.RequisitionItemId);

            record.AddEvent(new FulfillmentEvent(
                record.Id,
                record.RequisitionId,
                FulfillmentEventType.InventoryIssued,
                employeeId,
                processingDepartmentId,
                line.RequisitionItemId,
                item.InventoryItemId,
                previousIssued[line.RequisitionItemId],
                item.IssuedQuantity,
                requestReference,
                $"Warehouse issuance {issuance.IssuanceNumber}."));
        }

        await _repository.SaveChangesAsync(cancellationToken);

        return record;
    }

    public async Task<FulfillmentDetailsResponse> ReceiveAsync(
        Guid fulfillmentId,
        ReceiveFulfillmentRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var processingDepartmentId =
            await RequireProcessingEmployeeAsync("fulfillment.receive", cancellationToken);

        var record = await GetRecordForUpdateAsync(fulfillmentId, cancellationToken);

        if (request.RequestId == Guid.Empty)
            throw new ArgumentException(
                "A request idempotency identifier is required.",
                nameof(request));

        if (request.Items is null || request.Items.Count == 0)
            throw new ArgumentException(
                "At least one received quantity is required.",
                nameof(request));

        if (request.Items.Any(item => item.RequisitionItemId == Guid.Empty))
            throw new ArgumentException(
                "Every receiving item must reference a requisition item.",
                nameof(request));

        if (request.Items.Any(item => item.QuantityReceived <= 0))
            throw new ArgumentOutOfRangeException(
                nameof(request),
                "Every received quantity must be greater than zero.");

        if (request.Items.Select(item => item.RequisitionItemId).Distinct().Count()
            != request.Items.Count)
        {
            throw new InvalidOperationException(
                "A requisition item cannot appear more than once in a receiving confirmation.");
        }

        var requestReference = request.RequestId.ToString("D");

        if (record.Events.Any(evt =>
                evt.EventType == FulfillmentEventType.ItemsReceived &&
                string.Equals(
                    evt.ReferenceNumber,
                    requestReference,
                    StringComparison.OrdinalIgnoreCase)))
        {
            return await BuildDetailsAsync(record, cancellationToken);
        }

        var previousReceived = new Dictionary<Guid, decimal>();
        var receivedQuantities = new Dictionary<Guid, decimal>();
        var discrepancies = new List<string>();

        foreach (var requested in request.Items)
        {
            var item = record.GetItem(requested.RequisitionItemId);

            if (requested.QuantityReceived > item.OutstandingToReceiveQuantity)
                throw new InvalidOperationException(
                    $"Received quantity {requested.QuantityReceived} cannot " +
                    $"exceed the issued quantity waiting for receipt " +
                    $"{item.OutstandingToReceiveQuantity}.");

            previousReceived[requested.RequisitionItemId] = item.ReceivedQuantity;
            receivedQuantities[requested.RequisitionItemId] =
                requested.QuantityReceived;

            if (!string.IsNullOrWhiteSpace(requested.DiscrepancyNotes))
            {
                discrepancies.Add(
                    $"Item {requested.RequisitionItemId}: {requested.DiscrepancyNotes.Trim()}");
            }
        }

        record.RecordReceived(receivedQuantities, employeeId);

        foreach (var requested in request.Items)
        {
            var item = record.GetItem(requested.RequisitionItemId);
            var note = string.IsNullOrWhiteSpace(requested.DiscrepancyNotes)
                ? request.Remarks
                : requested.DiscrepancyNotes;

            record.AddEvent(new FulfillmentEvent(
                record.Id,
                record.RequisitionId,
                FulfillmentEventType.ItemsReceived,
                employeeId,
                processingDepartmentId,
                item.RequisitionItemId,
                item.InventoryItemId,
                previousReceived[item.RequisitionItemId],
                item.ReceivedQuantity,
                requestReference,
                note));

            if (!string.IsNullOrWhiteSpace(requested.DiscrepancyNotes) ||
                item.OutstandingToReceiveQuantity > 0)
            {
                record.AddEvent(new FulfillmentEvent(
                    record.Id,
                    record.RequisitionId,
                    FulfillmentEventType.ReceivingDiscrepancyReported,
                    employeeId,
                    record.RequestingDepartmentId,
                    item.RequisitionItemId,
                    item.InventoryItemId,
                    item.IssuedQuantity - item.ReceivedQuantity,
                    item.ReceivedQuantity,
                    requestReference,
                    string.IsNullOrWhiteSpace(requested.DiscrepancyNotes)
                        ? $"Outstanding quantity {item.OutstandingToReceiveQuantity} " +
                          "has not been received."
                        : requested.DiscrepancyNotes));
            }
        }

        if (discrepancies.Count > 0)
        {
            record.AddEvent(new FulfillmentEvent(
                record.Id,
                record.RequisitionId,
                FulfillmentEventType.ReceivingDiscrepancyReported,
                employeeId,
                processingDepartmentId,
                remarks: string.Join("; ", discrepancies)));
        }

        if (record.Status == FulfillmentStatus.Completed)
        {
            record.AddEvent(new FulfillmentEvent(
                record.Id,
                record.RequisitionId,
                FulfillmentEventType.FulfillmentCompleted,
                employeeId,
                processingDepartmentId,
                remarks: "All approved quantities were received."));
        }

        await _repository.SaveChangesAsync(cancellationToken);

        return await BuildDetailsAsync(record, cancellationToken);
    }

    public async Task<FulfillmentDetailsResponse> PlaceOnHoldAsync(
        Guid fulfillmentId,
        HoldFulfillmentRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        var processingDepartmentId =
            await RequireProcessingEmployeeAsync("fulfillment.prepare", cancellationToken);

        ArgumentNullException.ThrowIfNull(request);

        var record = await GetRecordForUpdateAsync(fulfillmentId, cancellationToken);

        record.PlaceOnHold(request.Reason);

        record.AddEvent(new FulfillmentEvent(
            record.Id,
            record.RequisitionId,
            FulfillmentEventType.FulfillmentPlacedOnHold,
            employeeId,
            processingDepartmentId,
            remarks: request.Reason));

        await _repository.SaveChangesAsync(cancellationToken);

        return await BuildDetailsAsync(record, cancellationToken);
    }

    public async Task<FulfillmentDetailsResponse> ResumeAsync(
        Guid fulfillmentId,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        var processingDepartmentId =
            await RequireProcessingEmployeeAsync("fulfillment.prepare", cancellationToken);

        var record = await GetRecordForUpdateAsync(fulfillmentId, cancellationToken);

        record.Resume();

        record.AddEvent(new FulfillmentEvent(
            record.Id,
            record.RequisitionId,
            FulfillmentEventType.FulfillmentResumed,
            employeeId,
            processingDepartmentId,
            remarks: "Fulfillment resumed."));

        await _repository.SaveChangesAsync(cancellationToken);

        return await BuildDetailsAsync(record, cancellationToken);
    }

    public async Task<FulfillmentDetailsResponse> CancelAsync(
        Guid fulfillmentId,
        HoldFulfillmentRequest request,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        var processingDepartmentId =
            await RequireProcessingEmployeeAsync("fulfillment.accept", cancellationToken);

        var record = await GetRecordForUpdateAsync(fulfillmentId, cancellationToken);

        record.Cancel();

        record.AddEvent(new FulfillmentEvent(
            record.Id,
            record.RequisitionId,
            FulfillmentEventType.FulfillmentCancelled,
            employeeId,
            processingDepartmentId,
            remarks: string.IsNullOrWhiteSpace(request?.Reason)
                ? "Fulfillment cancelled."
                : request.Reason));

        await _repository.SaveChangesAsync(cancellationToken);

        return await BuildDetailsAsync(record, cancellationToken);
    }

    public async Task<IReadOnlyCollection<FulfillmentEventResponse>>
        GetHistoryAsync(
            Guid fulfillmentId,
            CancellationToken cancellationToken = default)
    {
        if (fulfillmentId == Guid.Empty)
            throw new ArgumentException("Fulfillment ID is required.", nameof(fulfillmentId));

        await RequireProcessingEmployeeAsync("fulfillment.read", cancellationToken);

        var record = await _repository.GetByIdAsync(
            fulfillmentId,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Fulfillment '{fulfillmentId}' was not found.");

        var employeeIds = record.Events
            .Select(evt => evt.EmployeeId)
            .Distinct()
            .ToArray();

        var employees = await _organizationDirectory.GetEmployeesAsync(
            employeeIds,
            cancellationToken);

        return record.Events
            .OrderBy(evt => evt.OccurredAtUtc)
            .Select(evt => new FulfillmentEventResponse(
                evt.Id,
                evt.EventType.ToString(),
                evt.EmployeeId,
                employees.GetValueOrDefault(evt.EmployeeId)?.FullName,
                evt.DepartmentId,
                evt.RequisitionItemId,
                evt.InventoryItemId,
                evt.PreviousQuantity,
                evt.NewQuantity,
                evt.ReferenceNumber,
                evt.Remarks,
                evt.OccurredAtUtc))
            .ToArray();
    }

    public async Task<IReadOnlyCollection<FulfillmentWarehouseResponse>>
        GetWarehousesAsync(CancellationToken cancellationToken = default)
    {
        await RequireProcessingEmployeeAsync("fulfillment.read", cancellationToken);

        var warehouses = await _inventoryService.GetWarehousesAsync(
            cancellationToken);

        return warehouses
            .Select(warehouse => new FulfillmentWarehouseResponse(
                warehouse.WarehouseId,
                warehouse.Code,
                warehouse.Name,
                warehouse.IsActive))
            .ToArray();
    }

    public async Task<IReadOnlyCollection<FulfillmentStorageLocationResponse>>
        GetStorageLocationsAsync(
            Guid warehouseId,
            CancellationToken cancellationToken = default)
    {
        await RequireProcessingEmployeeAsync("fulfillment.read", cancellationToken);

        if (warehouseId == Guid.Empty)
            throw new ArgumentException("Warehouse is required.", nameof(warehouseId));

        var locations = await _inventoryService.GetStorageLocationsAsync(
            warehouseId,
            cancellationToken);

        return locations
            .Select(location => new FulfillmentStorageLocationResponse(
                location.StorageLocationId,
                location.WarehouseId,
                location.WarehouseCode,
                location.WarehouseName,
                location.Code,
                location.Name,
                location.IsActive))
            .ToArray();
    }

    public async Task<FulfillmentAvailabilityResponse> GetAvailabilityAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        await RequireProcessingEmployeeAsync("fulfillment.read", cancellationToken);

        if (inventoryItemId == Guid.Empty)
            throw new ArgumentException(
                "Inventory item is required.",
                nameof(inventoryItemId));

        var availability = await _inventoryService.GetAvailabilityAsync(
            inventoryItemId,
            cancellationToken);

        return new FulfillmentAvailabilityResponse(
            availability.InventoryItemId,
            availability.TotalAvailable,
            availability.Locations
                .Select(location => new FulfillmentLocationAvailabilityResponse(
                    location.WarehouseId,
                    location.StorageLocationId,
                    location.QuantityOnHand))
                .ToArray());
    }

    private async Task<Guid> RequireProcessingEmployeeAsync(
        string requiredPermission,
        CancellationToken cancellationToken)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);

        if (access is null)
            throw new UnauthorizedAccessException(
                "You do not have processing department access.");

        // Global visibility is not operational authority by itself. The
        // caller must also hold the functional permission for the action.
        if (!access.HasPermission(requiredPermission))
            throw new UnauthorizedAccessException(
                "You do not have permission to perform this fulfillment action.");

        var processingDepartmentId =
            await _processingDepartmentDirectory.GetProcessingDepartmentIdAsync(
                cancellationToken);

        // Global access (data.global.read, held by the System Administrator)
        // widens operational scope after the functional permission is checked.
        if (access.HasGlobalAccess)
        {
            var scopeDepartmentId =
                processingDepartmentId ?? access.DepartmentId;

            if (scopeDepartmentId is null)
                throw new UnauthorizedAccessException(
                    "A designated processing department is required to " +
                    "record fulfillment processing.");

            return scopeDepartmentId.Value;
        }

        if (access.DepartmentId is null)
            throw new UnauthorizedAccessException(
                "You do not have processing department access.");

        if (processingDepartmentId is null ||
            access.DepartmentId.Value != processingDepartmentId.Value)
        {
            throw new UnauthorizedAccessException(
                "Only authorized employees of the designated processing " +
                "department can perform this fulfillment action.");
        }

        return processingDepartmentId.Value;
    }

    private async Task<FulfillmentRecord> GetRecordForUpdateAsync(
        Guid fulfillmentId,
        CancellationToken cancellationToken)
    {
        if (fulfillmentId == Guid.Empty)
            throw new ArgumentException(
                "Fulfillment ID is required.",
                nameof(fulfillmentId));

        return await _repository.GetByIdAsync(fulfillmentId, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Fulfillment '{fulfillmentId}' was not found.");
    }

    private async Task<FulfillmentDetailsResponse> BuildDetailsAsync(
        FulfillmentRecord record,
        CancellationToken cancellationToken)
    {
        var requisition = await _requisitionSource.GetRequisitionAsync(
            record.RequisitionId,
            cancellationToken);

        var approvals = await _approvalLookup.GetApprovalsAsync(
            [record.RequisitionId],
            cancellationToken);

        approvals.TryGetValue(record.RequisitionId, out var approval);

        var inventoryItemIds = record.Items
            .Select(item => item.InventoryItemId)
            .Distinct()
            .ToArray();

        var inventoryItems = await _inventoryService.GetItemsAsync(
            inventoryItemIds,
            cancellationToken);

        var availabilityByItem = new Dictionary<Guid, FulfillmentItemAvailability>();

        foreach (var inventoryItemId in inventoryItemIds)
        {
            availabilityByItem[inventoryItemId] =
                await _inventoryService.GetAvailabilityAsync(
                    inventoryItemId,
                    cancellationToken);
        }

        var warehouseIds = record.Items
            .Where(item => item.WarehouseId.HasValue)
            .Select(item => item.WarehouseId!.Value)
            .Concat(record.PickingRecords.Select(picking => picking.WarehouseId))
            .Distinct()
            .ToArray();

        var warehouses = new Dictionary<Guid, FulfillmentWarehouseInfo>();

        foreach (var warehouseId in warehouseIds)
        {
            var warehouse = await _inventoryService.GetWarehouseAsync(
                warehouseId,
                cancellationToken);

            if (warehouse is not null)
                warehouses[warehouseId] = warehouse;
        }

        var locationIds = record.Items
            .Where(item => item.StorageLocationId.HasValue)
            .Select(item => item.StorageLocationId!.Value)
            .Concat(record.PickingRecords.Select(picking => picking.StorageLocationId))
            .Distinct()
            .ToArray();

        var locations = new Dictionary<Guid, FulfillmentStorageLocationInfo>();

        foreach (var locationId in locationIds)
        {
            var location = await _inventoryService.GetStorageLocationAsync(
                locationId,
                cancellationToken);

            if (location is not null)
                locations[locationId] = location;
        }

        var departmentIds = new List<Guid>
        {
            record.RequestingDepartmentId,
            record.ProcessingDepartmentId
        };

        var employeeIds = new List<Guid>
        {
            record.RequestedByEmployeeId,
            record.AcceptedByEmployeeId
        };

        if (record.VerifiedByEmployeeId is Guid verifiedBy)
            employeeIds.Add(verifiedBy);

        if (record.ReceivedByEmployeeId is Guid receivedBy)
            employeeIds.Add(receivedBy);

        employeeIds.AddRange(record.Events.Select(evt => evt.EmployeeId));
        employeeIds.AddRange(record.PickingRecords.Select(picking => picking.PickedByEmployeeId));
        employeeIds.AddRange(record.Packages.Select(package => package.PackedByEmployeeId));

        if (approval is not null)
            employeeIds.AddRange(approval.Steps.Select(step => step.ApproverEmployeeId));

        // Organization uses one scoped DbContext for both lookups.
        var employees = await _organizationDirectory.GetEmployeesAsync(
            employeeIds.Distinct().ToArray(),
            cancellationToken);

        var departments = await _organizationDirectory.GetDepartmentsAsync(
            departmentIds.Distinct().ToArray(),
            cancellationToken);

        var issuances = await _issuanceGateway.GetHistoryAsync(
            record.RequisitionId,
            cancellationToken);

        var department = departments.GetValueOrDefault(record.RequestingDepartmentId);
        var requester = employees.GetValueOrDefault(record.RequestedByEmployeeId);

        var approvalResponse = approval is null
            ? new FulfillmentApprovalResponse(false, false, null, [])
            : new FulfillmentApprovalResponse(
                approval.IsCompleted,
                approval.IsRejected,
                approval.CompletedAtUtc,
                approval.Steps
                    .OrderBy(step => step.SequenceOrder)
                    .Select(step => new FulfillmentApprovalStepResponse(
                        step.SequenceOrder,
                        step.ApproverEmployeeId,
                        employees.GetValueOrDefault(step.ApproverEmployeeId)?.FullName,
                        step.Status,
                        step.ActedAtUtc,
                        step.Comments))
                    .ToArray());

        var itemResponses = record.Items
            .Select(item =>
            {
                var inventoryItem = inventoryItems.GetValueOrDefault(item.InventoryItemId);
                var availability = availabilityByItem.GetValueOrDefault(item.InventoryItemId);
                var warehouse = item.WarehouseId.HasValue
                    ? warehouses.GetValueOrDefault(item.WarehouseId.Value)
                    : null;
                var location = item.StorageLocationId.HasValue
                    ? locations.GetValueOrDefault(item.StorageLocationId.Value)
                    : null;

                return new FulfillmentItemResponse(
                    item.Id,
                    item.RequisitionItemId,
                    item.InventoryItemId,
                    inventoryItem?.StockNumber,
                    inventoryItem?.Name,
                    inventoryItem?.UnitOfMeasure,
                    item.ApprovedQuantity,
                    item.AllocatedQuantity,
                    item.PreparedQuantity,
                    item.PackedQuantity,
                    item.IssuedQuantity,
                    item.ReceivedQuantity,
                    item.OutstandingQuantity,
                    item.RemainingToAllocateQuantity,
                    item.RemainingToPrepareQuantity,
                    item.RemainingToPackQuantity,
                    item.PreparedNotIssuedQuantity,
                    item.PackedNotIssuedQuantity,
                    item.OutstandingToReceiveQuantity,
                    availability?.TotalAvailable ?? 0m,
                    item.WarehouseId,
                    warehouse?.Code,
                    warehouse?.Name,
                    item.StorageLocationId,
                    location?.Code,
                    location?.Name);
            })
            .ToArray();

        var pickingRecordResponses = record.PickingRecords
            .OrderBy(picking => picking.PickedAtUtc)
            .Select(picking =>
            {
                var inventoryItem = inventoryItems.GetValueOrDefault(picking.InventoryItemId);
                var warehouse = warehouses.GetValueOrDefault(picking.WarehouseId);
                var location = locations.GetValueOrDefault(picking.StorageLocationId);

                return new FulfillmentPickingRecordResponse(
                    picking.Id,
                    picking.RequisitionItemId,
                    picking.InventoryItemId,
                    inventoryItem?.StockNumber,
                    inventoryItem?.Name,
                    inventoryItem?.UnitOfMeasure,
                    picking.WarehouseId,
                    warehouse?.Code,
                    warehouse?.Name,
                    picking.StorageLocationId,
                    location?.Code,
                    location?.Name,
                    picking.QuantityPicked,
                    picking.PickedByEmployeeId,
                    employees.GetValueOrDefault(picking.PickedByEmployeeId)?.FullName,
                    picking.Remarks,
                    picking.PickedAtUtc);
            })
            .ToArray();

        var packageResponses = record.Packages
            .OrderBy(package => package.PackedAtUtc)
            .Select(package => new FulfillmentPackageResponse(
                package.Id,
                package.PackageNumber,
                package.PackedByEmployeeId,
                employees.GetValueOrDefault(package.PackedByEmployeeId)?.FullName,
                package.Remarks,
                package.PackedAtUtc,
                package.Items
                    .OrderBy(packageItem => packageItem.RequisitionItemId)
                    .Select(packageItem =>
                    {
                        var inventoryItem = inventoryItems.GetValueOrDefault(
                            packageItem.InventoryItemId);

                        return new FulfillmentPackageItemResponse(
                            packageItem.Id,
                            packageItem.RequisitionItemId,
                            packageItem.InventoryItemId,
                            inventoryItem?.StockNumber,
                            inventoryItem?.Name,
                            inventoryItem?.UnitOfMeasure,
                            packageItem.QuantityPacked);
                    })
                    .ToArray()))
            .ToArray();

        var eventResponses = record.Events
            .OrderBy(evt => evt.OccurredAtUtc)
            .Select(evt => new FulfillmentEventResponse(
                evt.Id,
                evt.EventType.ToString(),
                evt.EmployeeId,
                employees.GetValueOrDefault(evt.EmployeeId)?.FullName,
                evt.DepartmentId,
                evt.RequisitionItemId,
                evt.InventoryItemId,
                evt.PreviousQuantity,
                evt.NewQuantity,
                evt.ReferenceNumber,
                evt.Remarks,
                evt.OccurredAtUtc))
            .ToArray();

        return new FulfillmentDetailsResponse(
            record.Id,
            record.RequisitionId,
            requisition?.RequisitionNumber ?? record.RequisitionNumber,
            record.RequestingDepartmentId,
            department?.Code,
            department?.Name,
            record.RequestedByEmployeeId,
            requester?.FullName,
            requisition?.RequestedAtUtc ?? record.CreatedAtUtc,
            requisition?.Purpose ?? string.Empty,
            record.FinalApprovedAtUtc,
            record.Status.ToString(),
            record.AcceptedByEmployeeId,
            employees.GetValueOrDefault(record.AcceptedByEmployeeId)?.FullName,
            record.AcceptedAtUtc,
            record.AcceptedByEmployeeId,
            employees.GetValueOrDefault(record.AcceptedByEmployeeId)?.FullName,
            record.VerifiedAtUtc.HasValue,
            record.VerifiedByEmployeeId,
            record.VerifiedAtUtc,
            record.ReceivedByEmployeeId,
            record.LastReceivedAtUtc,
            record.CompletedAtUtc,
            record.HoldReason,
            approvalResponse,
            itemResponses,
            pickingRecordResponses,
            packageResponses,
            eventResponses,
            issuances
                .Select(issuance => new FulfillmentIssuanceHistoryItemResponse(
                    issuance.IssuanceId,
                    issuance.IssuanceNumber,
                    issuance.IssuedAtUtc,
                    issuance.Status,
                    issuance.Remarks,
                    issuance.Lines
                        .Select(line => new FulfillmentIssuanceHistoryLineResponse(
                            line.RequisitionItemId,
                            line.InventoryItemId,
                            line.StorageLocationId,
                            line.QuantityIssued))
                        .ToArray()))
                .ToArray());
    }

    public async Task<FulfillmentPickingDocumentResponse> GetPickingDocumentAsync(
        Guid fulfillmentId,
        CancellationToken cancellationToken = default)
    {
        await RequireProcessingEmployeeAsync("fulfillment.read", cancellationToken);

        var record = await GetRecordForUpdateAsync(fulfillmentId, cancellationToken);

        var departments = await _organizationDirectory.GetDepartmentsAsync(
            [record.RequestingDepartmentId, record.ProcessingDepartmentId],
            cancellationToken);

        var employees = await _organizationDirectory.GetEmployeesAsync(
            record.PickingRecords
                .Select(picking => picking.PickedByEmployeeId)
                .Distinct()
                .ToArray(),
            cancellationToken);

        var inventoryItems = await _inventoryService.GetItemsAsync(
            record.PickingRecords
                .Select(picking => picking.InventoryItemId)
                .Distinct()
                .ToArray(),
            cancellationToken);

        var warehouses = new Dictionary<Guid, FulfillmentWarehouseInfo>();

        foreach (var warehouseId in record.PickingRecords
            .Select(picking => picking.WarehouseId)
            .Distinct())
        {
            var warehouse = await _inventoryService.GetWarehouseAsync(
                warehouseId,
                cancellationToken);

            if (warehouse is not null)
                warehouses[warehouseId] = warehouse;
        }

        var locations = new Dictionary<Guid, FulfillmentStorageLocationInfo>();

        foreach (var locationId in record.PickingRecords
            .Select(picking => picking.StorageLocationId)
            .Distinct())
        {
            var location = await _inventoryService.GetStorageLocationAsync(
                locationId,
                cancellationToken);

            if (location is not null)
                locations[locationId] = location;
        }

        var requestingDepartment = departments.GetValueOrDefault(
            record.RequestingDepartmentId);
        var processingDepartment = departments.GetValueOrDefault(
            record.ProcessingDepartmentId);

        var lines = record.PickingRecords
            .OrderBy(picking => picking.PickedAtUtc)
            .Select(picking =>
            {
                var inventoryItem = inventoryItems.GetValueOrDefault(picking.InventoryItemId);
                var warehouse = warehouses.GetValueOrDefault(picking.WarehouseId);
                var location = locations.GetValueOrDefault(picking.StorageLocationId);

                return new FulfillmentPickingDocumentLineResponse(
                    picking.Id,
                    picking.RequisitionItemId,
                    picking.InventoryItemId,
                    inventoryItem?.StockNumber,
                    inventoryItem?.Name,
                    inventoryItem?.UnitOfMeasure,
                    picking.WarehouseId,
                    warehouse?.Code,
                    warehouse?.Name,
                    picking.StorageLocationId,
                    location?.Code,
                    location?.Name,
                    picking.QuantityPicked,
                    picking.PickedByEmployeeId,
                    employees.GetValueOrDefault(picking.PickedByEmployeeId)?.FullName,
                    picking.Remarks,
                    picking.PickedAtUtc);
            })
            .ToArray();

        return new FulfillmentPickingDocumentResponse(
            record.Id,
            record.RequisitionId,
            record.RequisitionNumber,
            record.RequestingDepartmentId,
            requestingDepartment?.Code,
            requestingDepartment?.Name,
            record.ProcessingDepartmentId,
            processingDepartment?.Code,
            processingDepartment?.Name,
            DateTime.UtcNow,
            lines);
    }

    public async Task<FulfillmentPackingDocumentResponse> GetPackingDocumentAsync(
        Guid fulfillmentId,
        CancellationToken cancellationToken = default)
    {
        await RequireProcessingEmployeeAsync("fulfillment.read", cancellationToken);

        var record = await GetRecordForUpdateAsync(fulfillmentId, cancellationToken);

        var departments = await _organizationDirectory.GetDepartmentsAsync(
            [record.RequestingDepartmentId, record.ProcessingDepartmentId],
            cancellationToken);

        var employees = await _organizationDirectory.GetEmployeesAsync(
            record.Packages
                .Select(package => package.PackedByEmployeeId)
                .Distinct()
                .ToArray(),
            cancellationToken);

        var inventoryItemIds = record.Packages
            .SelectMany(package => package.Items)
            .Select(packageItem => packageItem.InventoryItemId)
            .Distinct()
            .ToArray();

        var inventoryItems = await _inventoryService.GetItemsAsync(
            inventoryItemIds,
            cancellationToken);

        var packages = record.Packages
            .OrderBy(package => package.PackedAtUtc)
            .Select(package => new FulfillmentPackingDocumentPackageResponse(
                package.Id,
                package.PackageNumber,
                package.PackedByEmployeeId,
                employees.GetValueOrDefault(package.PackedByEmployeeId)?.FullName,
                package.Remarks,
                package.PackedAtUtc,
                package.Items
                    .OrderBy(packageItem => packageItem.RequisitionItemId)
                    .Select(packageItem =>
                    {
                        var inventoryItem = inventoryItems.GetValueOrDefault(
                            packageItem.InventoryItemId);

                        return new FulfillmentPackingDocumentItemResponse(
                            packageItem.RequisitionItemId,
                            packageItem.InventoryItemId,
                            inventoryItem?.StockNumber,
                            inventoryItem?.Name,
                            inventoryItem?.UnitOfMeasure,
                            packageItem.QuantityPacked);
                    })
                    .ToArray()))
            .ToArray();

        var requestingDepartment = departments.GetValueOrDefault(
            record.RequestingDepartmentId);
        var processingDepartment = departments.GetValueOrDefault(
            record.ProcessingDepartmentId);

        return new FulfillmentPackingDocumentResponse(
            record.Id,
            record.RequisitionId,
            record.RequisitionNumber,
            record.RequestingDepartmentId,
            requestingDepartment?.Code,
            requestingDepartment?.Name,
            record.ProcessingDepartmentId,
            processingDepartment?.Code,
            processingDepartment?.Name,
            DateTime.UtcNow,
            packages.Length,
            packages.Sum(package => package.Items.Sum(item => item.QuantityPacked)),
            packages);
    }

    private static void EnsurePackageReplayMatches(
        FulfillmentPackage existing,
        CreateFulfillmentPackageRequest request)
    {
        var existingQuantities = existing.Items.ToDictionary(
            item => item.RequisitionItemId,
            item => item.QuantityPacked);

        if (existingQuantities.Count != request.Items.Count ||
            request.Items.Any(item =>
                !existingQuantities.TryGetValue(
                    item.RequisitionItemId,
                    out var quantity) ||
                quantity != item.QuantityPacked))
        {
            throw new FulfillmentConflictException(
                "The request idempotency identifier was already used for " +
                "a different package payload.");
        }
    }

    private static bool IsDuplicateKeyException(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            var name = current.GetType().Name;

            if (name is "DbUpdateException" or "DbUpdateConcurrencyException")
                return true;
        }

        return false;
    }
}
