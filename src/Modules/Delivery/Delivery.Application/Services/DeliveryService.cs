using BuildingBlocks.Application.Security;
using Delivery.Application.Contracts;
using Delivery.Application.DTOs;
using Delivery.Application.Interfaces;
using Delivery.Domain.Entities;
using Delivery.Domain.Enums;
using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;

namespace Delivery.Application.Services;

public sealed class DeliveryService : IDeliveryService
{
    private static readonly HashSet<string> DeliverableRequisitionStatuses =
        new(StringComparer.Ordinal)
        {
            "Approved",
            "FulfillmentInProgress"
        };

    private readonly IDeliveryRepository _repository;
    private readonly IInventoryService _inventoryService;
    private readonly IRequisitionDeliveryLookup _requisitionLookup;
    private readonly IDeliveryDispatchUnitOfWork _dispatchUnitOfWork;
    private readonly IAccessContextProvider _accessContextProvider;
    private readonly IDeliveryIssuanceLookup _issuanceLookup;
    private readonly IProcessingDepartmentDirectory _processingDepartmentDirectory;

public DeliveryService(
    IDeliveryRepository repository,
    IInventoryService inventoryService,
    IRequisitionDeliveryLookup requisitionLookup,
    IDeliveryDispatchUnitOfWork dispatchUnitOfWork,
    IAccessContextProvider accessContextProvider,
    IDeliveryIssuanceLookup issuanceLookup,
    IProcessingDepartmentDirectory processingDepartmentDirectory)
{
    _repository = repository;
    _inventoryService = inventoryService;
    _requisitionLookup = requisitionLookup;
    _dispatchUnitOfWork = dispatchUnitOfWork;
    _accessContextProvider = accessContextProvider;
    _issuanceLookup = issuanceLookup;
    _processingDepartmentDirectory = processingDepartmentDirectory;
}

private async Task<AccessContext?> GetAccessContextAsync(
    CancellationToken cancellationToken = default)
{
    return await _accessContextProvider.GetAsync(cancellationToken);
}

    public async Task<DeliveryResponse> CreateAsync(
        CreateDeliveryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Items is null || request.Items.Count == 0)
        {
            throw new ArgumentException(
                "A delivery must contain at least one item.",
                nameof(request));
        }

        var requisition = await _requisitionLookup.GetRequisitionAsync(
            request.RequisitionId,
            cancellationToken);

        if (requisition is null)
        {
            throw new KeyNotFoundException(
                $"Requisition '{request.RequisitionId}' was not found.");
        }

        // A formal issuance can fully issue a requisition and move it to
        // Fulfilled before its delivery is prepared. A fulfillment-linked
        // delivery is therefore allowed for a fulfilled requisition; an
        // unlinked delivery is not.
        var isDeliverableStatus =
            DeliverableRequisitionStatuses.Contains(requisition.Status) ||
            (request.IssuanceId.HasValue &&
             string.Equals(
                 requisition.Status,
                 "Fulfilled",
                 StringComparison.Ordinal));

        if (!isDeliverableStatus)
        {
            throw new InvalidOperationException(
                $"A delivery can only be prepared for an approved requisition. " +
                $"Requisition '{requisition.RequisitionNumber}' is currently " +
                $"'{requisition.Status}'.");
        }

        // Department ownership: a delivery can only be created for a requisition
        // belonging to the caller's own department. A missing access context or
        // a missing department denies the request; data.global.read widens read
        // visibility only and never grants a write.
        var access = await GetAccessContextAsync(cancellationToken);
        var hasGlobalAccess = access?.HasGlobalAccess ?? false;
        Guid? ownDepartmentId = access?.DepartmentId;

        if (!hasGlobalAccess && ownDepartmentId is not Guid)
        {
            throw new UnauthorizedAccessException(
                "You do not have department-scoped access to create a delivery.");
        }

        // A fulfillment-linked delivery may be prepared by the designated
        // centralized processing department; other deliveries stay limited to
        // the requesting department.
        var isProcessingDepartment = false;

        if (request.IssuanceId.HasValue)
        {
            var processingDepartmentId =
                await _processingDepartmentDirectory.GetProcessingDepartmentIdAsync(
                    cancellationToken);

            isProcessingDepartment =
                ownDepartmentId.HasValue &&
                processingDepartmentId.HasValue &&
                ownDepartmentId.Value == processingDepartmentId.Value;
        }

        if (!hasGlobalAccess &&
            requisition.DepartmentId != ownDepartmentId &&
            !(isProcessingDepartment && request.IssuanceId.HasValue))
        {
            throw new UnauthorizedAccessException(
                "A delivery can only be prepared for a requisition belonging to " +
                "your own department or, for issued items, by the processing " +
                "department.");
        }

        foreach (var item in request.Items)
        {
            var inventoryItem = await _inventoryService.GetItemByIdAsync(
                item.InventoryItemId,
                cancellationToken);

            if (inventoryItem is null)
            {
                throw new KeyNotFoundException(
                    $"Inventory item '{item.InventoryItemId}' was not found.");
            }

            if (!inventoryItem.IsActive)
            {
                throw new InvalidOperationException(
                    $"Inventory item '{inventoryItem.ItemCode}' is inactive " +
                    "and cannot be prepared for delivery.");
            }
        }

        var requestedQuantities = requisition.Items
            .GroupBy(item => item.InventoryItemId)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(item => (decimal)item.QuantityRequested));

        var existingDeliveries = await _repository.GetByRequisitionIdAsync(
            requisition.RequisitionId,
            cancellationToken);

        var preparedQuantities = existingDeliveries
            .Where(delivery => delivery.Status != DeliveryStatus.Cancelled)
            .SelectMany(delivery => delivery.Items)
            .GroupBy(item => item.InventoryItemId)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(item => item.QuantityPrepared));

        foreach (var item in request.Items)
        {
            if (!requestedQuantities.TryGetValue(
                    item.InventoryItemId,
                    out var requestedQuantity))
            {
                throw new InvalidOperationException(
                    $"Inventory item '{item.InventoryItemId}' is not part of " +
                    $"requisition '{requisition.RequisitionNumber}'.");
            }

            preparedQuantities.TryGetValue(
                item.InventoryItemId,
                out var alreadyPrepared);

            if (alreadyPrepared + item.QuantityPrepared > requestedQuantity)
            {
                throw new InvalidOperationException(
                    $"Quantity prepared for inventory item " +
                    $"'{item.InventoryItemId}' exceeds the quantity requested on " +
                    $"requisition '{requisition.RequisitionNumber}'. " +
                    $"Requested: {requestedQuantity}, already prepared: " +
                    $"{alreadyPrepared}, requested in this delivery: " +
                    $"{item.QuantityPrepared}.");
            }
        }

        DeliveryIssuanceSource? issuance = null;

        if (request.IssuanceId is Guid issuanceId)
        {
            issuance = await _issuanceLookup.GetIssuanceAsync(
                issuanceId,
                cancellationToken)
                ?? throw new KeyNotFoundException(
                    $"Issuance document '{issuanceId}' was not found.");

            if (!string.Equals(
                    issuance.Status,
                    "Issued",
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "A delivery can only be linked to an issued issuance document.");
            }

            if (issuance.RequisitionId != requisition.RequisitionId)
            {
                throw new InvalidOperationException(
                    "The issuance document does not belong to the selected requisition.");
            }

            ValidateLinkedQuantities(
                request,
                issuance,
                existingDeliveries);
        }

        var deliveryNumber =
            $"DEL-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..32];

        var delivery = new Delivery.Domain.Entities.Delivery(
            deliveryNumber,
            request.RequisitionId,
            request.PreparedByEmployeeId,
            request.Remarks);

        if (issuance is not null)
            delivery.LinkToIssuance(issuance.IssuanceId);

        foreach (var item in request.Items)
        {
            var deliveryItem = new DeliveryItem(
                item.InventoryItemId,
                item.StorageLocationId,
                item.QuantityPrepared);

            delivery.AddItem(deliveryItem);
        }

        await _repository.AddAsync(delivery, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);

        return MapToResponse(delivery);
    }

    public async Task<DeliveryResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var access = await GetAccessContextAsync(cancellationToken);

        if (access is null)
        {
            return null;
        }

        var delivery = await _repository.GetByIdAsync(
            id,
            cancellationToken);

        if (delivery is null)
        {
            return null;
        }

        // Department-scoped read: own department or global read. A missing
        // department denies the read instead of widening it.
        if (access.HasGlobalAccess)
        {
            return MapToResponse(delivery);
        }

        if (access.DepartmentId is not Guid ownDepartmentId)
        {
            return null;
        }

        if (delivery.RequisitionId != Guid.Empty)
        {
            var requisition = await _requisitionLookup.GetRequisitionAsync(
                delivery.RequisitionId,
                cancellationToken);

            if (requisition is not null &&
                requisition.DepartmentId == ownDepartmentId)
            {
                return MapToResponse(delivery);
            }
        }

        return null;
    }

    public async Task<IReadOnlyList<DeliveryResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var access = await GetAccessContextAsync(cancellationToken);

        if (access is null)
        {
            return [];
        }

        var deliveries = await _repository.GetAllAsync(cancellationToken);

        if (access.HasGlobalAccess)
        {
            return deliveries.Select(MapToResponse).ToList();
        }

        if (access.DepartmentId is null)
        {
            return [];
        }

        var departmentId = access.DepartmentId.Value;

        // Filter deliveries by requisition department ownership.
        // We materialize the deliveries first, then look up requisitions
        // department information to avoid async lambdas in Where.
var authorizedDeliveries = await FilterDeliveriesByDepartment(
                deliveries,
                departmentId,
                cancellationToken);

var responses = new List<DeliveryResponse>();
        foreach (var delivery in authorizedDeliveries)
        {
            responses.Add(MapToResponse(delivery));
        }
        return responses;
    }

    private async Task<List<Domain.Entities.Delivery>>
        FilterDeliveriesByDepartment(
            IReadOnlyList<Domain.Entities.Delivery> deliveries,
            Guid departmentId,
            CancellationToken cancellationToken)
    {
        // Extract all requisition IDs that have values
        var requisitionIds = deliveries
            .Where(delivery => delivery.RequisitionId != Guid.Empty)
            .Select(delivery => delivery.RequisitionId)
            .Distinct()
            .ToList();

        // Look up all requisitions in one batch
        var requisitionDtos = new Dictionary<Guid, Application.DTOs.RequisitionDeliverySource>();
        foreach (var requisitionId in requisitionIds)
        {
            var dto = await _requisitionLookup.GetRequisitionAsync(
                requisitionId,
                cancellationToken);

            if (dto is not null)
            {
                requisitionDtos[requisitionId] = dto;
            }
        }

        // Filter deliveries based on requisition department ownership
        return deliveries.Where(
            delivery =>
            {
                if (delivery.RequisitionId == Guid.Empty)
                    return false;

                if (requisitionDtos.TryGetValue(
                        delivery.RequisitionId,
                        out var requisitionDto))
                {
                    return requisitionDto.DepartmentId == departmentId;
                }

                return false;
            }).ToList();
    }

    public async Task<DeliveryResponse> MarkReadyForDispatchAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var access = await GetAccessContextAsync(cancellationToken);
        var hasGlobalAccess = access?.HasGlobalAccess ?? false;
        Guid? ownDepartmentId = access?.DepartmentId;

        if (!hasGlobalAccess && ownDepartmentId is not Guid)
        {
            throw new UnauthorizedAccessException(
                "You do not have department-scoped access to modify a delivery.");
        }

        var delivery = await GetDeliveryOrThrowAsync(
            id,
            cancellationToken);

        // Department check: only the delivery's own department may mark it ready.
        if (delivery.RequisitionId != Guid.Empty)
        {
            var requisition = await _requisitionLookup.GetRequisitionAsync(
                delivery.RequisitionId,
                cancellationToken);

            if (!hasGlobalAccess &&
                (requisition is null ||
                 requisition.DepartmentId != ownDepartmentId))
            {
                throw new UnauthorizedAccessException(
                    "You do not have department-scoped access to mark this delivery " +
                    "ready for dispatch.");
            }
        }

        delivery.MarkReadyForDispatch();

        await _repository.SaveChangesAsync(cancellationToken);

        return MapToResponse(delivery);
    }

    public async Task<DeliveryResponse> DispatchAsync(
        Guid id,
        Guid dispatchedByEmployeeId,
        CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Delivery ID cannot be empty.",
                nameof(id));
        }

        if (dispatchedByEmployeeId == Guid.Empty)
        {
            throw new ArgumentException(
                "The dispatching employee ID is required.",
                nameof(dispatchedByEmployeeId));
        }

        var access = await GetAccessContextAsync(cancellationToken);
        var hasGlobalAccess = access?.HasGlobalAccess ?? false;
        Guid? ownDepartmentId = access?.DepartmentId;

        if (!hasGlobalAccess && ownDepartmentId is not Guid)
        {
            throw new UnauthorizedAccessException(
                "You do not have department-scoped access to dispatch a delivery.");
        }

        // A fulfillment-linked delivery transfers stock that a formal issuance
        // already deducted. It must not deduct the same quantity again, so it
        // only changes its own status.
        var existing = await _repository.GetByIdAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Delivery '{id}' was not found.");

        if (existing.IsFulfillmentLinked)
        {
            await EnsureDeliveryDepartmentAccessAsync(
                existing,
                hasGlobalAccess,
                ownDepartmentId,
                cancellationToken);

            if (existing.Status != DeliveryStatus.ReadyForDispatch)
            {
                throw new InvalidOperationException(
                    "Only deliveries ready for dispatch can be dispatched.");
            }

            if (existing.IssuanceId is Guid linkedIssuanceId)
            {
                var issuance = await _issuanceLookup.GetIssuanceAsync(
                    linkedIssuanceId,
                    cancellationToken);

                if (issuance is null ||
                    !string.Equals(
                        issuance.Status,
                        "Issued",
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "The linked issuance document is no longer valid for dispatch.");
                }
            }

            existing.Dispatch(dispatchedByEmployeeId);

            await _repository.SaveChangesAsync(cancellationToken);

            return MapToResponse(existing);
        }

        // The status check, the stock deduction and the status save belong to
        // one operation. They are written through two module DbContexts, so
        // the unit of work puts both into one database transaction.
        return await _dispatchUnitOfWork.ExecuteAsync(
            async token =>
            {
                // Read the delivery while its row is locked. A second
                // dispatch of the same delivery waits here until this
                // transaction commits or rolls back, so it sees the new
                // status and does not deduct stock twice.
                var delivery = await _repository.GetByIdForDispatchAsync(
                    id,
                    token)
                    ?? throw new KeyNotFoundException(
                        $"Delivery '{id}' was not found.");

                // Department check: only the delivery's own department may dispatch.
                if (delivery.RequisitionId != Guid.Empty)
                {
                    var requisition = await _requisitionLookup.GetRequisitionAsync(
                        delivery.RequisitionId,
                        token);

                    if (!hasGlobalAccess &&
                        (requisition is null ||
                         requisition.DepartmentId != ownDepartmentId))
                    {
                        throw new UnauthorizedAccessException(
                            "You do not have department-scoped access to dispatch " +
                            "this delivery.");
                    }
                }

                if (delivery.Status != DeliveryStatus.ReadyForDispatch)
                {
                    throw new InvalidOperationException(
                        "Only deliveries ready for dispatch can be dispatched.");
                }

                var stockIssueRequest = new IssueStockAtLocationBatchRequest(
                    ReferenceNumber: delivery.DeliveryNumber,
                    Items: delivery.Items.Select(item =>
                        new IssueStockAtLocationBatchItemRequest(
                            item.InventoryItemId,
                            item.StorageLocationId,
                            item.QuantityPrepared)).ToArray(),
                    Remarks: $"Stock issued for delivery {delivery.DeliveryNumber}");

                // Deduct stock from the specified storage locations.
                await _inventoryService.IssueStockAtLocationBatchAsync(
                    stockIssueRequest,
                    token);

                // Update delivery status only after the stock issue succeeds.
                delivery.Dispatch(dispatchedByEmployeeId);

                await _repository.SaveChangesAsync(token);

                return MapToResponse(delivery);
            },
            cancellationToken);
    }

    public async Task CancelAsync(
        Guid id,
        string? remarks = null,
        CancellationToken cancellationToken = default)
    {
        var access = await GetAccessContextAsync(cancellationToken);
        var hasGlobalAccess = access?.HasGlobalAccess ?? false;
        Guid? ownDepartmentId = access?.DepartmentId;

        if (!hasGlobalAccess && ownDepartmentId is not Guid)
        {
            throw new UnauthorizedAccessException(
                "You do not have department-scoped access to cancel a delivery.");
        }

        var delivery = await GetDeliveryOrThrowAsync(
            id,
            cancellationToken);

        // Department check: only the delivery's own department may cancel.
        if (delivery.RequisitionId != Guid.Empty)
        {
            var requisition = await _requisitionLookup.GetRequisitionAsync(
                delivery.RequisitionId,
                cancellationToken);

            if (!hasGlobalAccess &&
                (requisition is null ||
                 requisition.DepartmentId != ownDepartmentId))
            {
                throw new UnauthorizedAccessException(
                    "You do not have department-scoped access to cancel this delivery.");
            }
        }

        delivery.Cancel(remarks);

        await _repository.SaveChangesAsync(cancellationToken);
    }

    private static void ValidateLinkedQuantities(
        CreateDeliveryRequest request,
        DeliveryIssuanceSource issuance,
        IReadOnlyList<Domain.Entities.Delivery> existingDeliveries)
    {
        var issuedByKey = issuance.Lines
            .GroupBy(line => (line.InventoryItemId, line.StorageLocationId))
            .ToDictionary(
                group => group.Key,
                group => group.Sum(line => line.QuantityIssued));

        // Quantities already linked to other non-cancelled deliveries for the
        // same issuance count against the issued quantity, so partial
        // deliveries can never exceed what was actually issued.
        var alreadyLinked = existingDeliveries
            .Where(delivery =>
                delivery.Status != DeliveryStatus.Cancelled &&
                delivery.IssuanceId == issuance.IssuanceId)
            .SelectMany(delivery => delivery.Items)
            .GroupBy(item => (item.InventoryItemId, item.StorageLocationId))
            .ToDictionary(
                group => group.Key,
                group => group.Sum(item => item.QuantityPrepared));

        foreach (var item in request.Items)
        {
            var key = (item.InventoryItemId, item.StorageLocationId);

            if (!issuedByKey.TryGetValue(key, out var issuedQuantity))
            {
                throw new InvalidOperationException(
                    "The delivery item and storage location do not exist on " +
                    $"issuance document '{issuance.IssuanceNumber}'.");
            }

            alreadyLinked.TryGetValue(key, out var linkedQuantity);

            if (linkedQuantity + item.QuantityPrepared > issuedQuantity)
            {
                throw new InvalidOperationException(
                    "The delivery quantity cannot exceed the quantity formally " +
                    $"issued on '{issuance.IssuanceNumber}'. Issued: " +
                    $"{issuedQuantity}, already linked: {linkedQuantity}, " +
                    $"requested: {item.QuantityPrepared}.");
            }
        }
    }

    private async Task EnsureDeliveryDepartmentAccessAsync(
        Domain.Entities.Delivery delivery,
        bool hasGlobalAccess,
        Guid? ownDepartmentId,
        CancellationToken cancellationToken)
    {
        if (hasGlobalAccess || delivery.RequisitionId == Guid.Empty)
            return;

        var requisition = await _requisitionLookup.GetRequisitionAsync(
            delivery.RequisitionId,
            cancellationToken);

        if (requisition is not null &&
            requisition.DepartmentId == ownDepartmentId)
        {
            return;
        }

        if (delivery.IsFulfillmentLinked && ownDepartmentId.HasValue)
        {
            var processingDepartmentId =
                await _processingDepartmentDirectory.GetProcessingDepartmentIdAsync(
                    cancellationToken);

            if (processingDepartmentId.HasValue &&
                processingDepartmentId.Value == ownDepartmentId.Value)
            {
                return;
            }
        }

        throw new UnauthorizedAccessException(
            "You do not have department-scoped access to dispatch this delivery.");
    }

    private async Task<Delivery.Domain.Entities.Delivery>
        GetDeliveryOrThrowAsync(
            Guid id,
            CancellationToken cancellationToken)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Delivery ID cannot be empty.",
                nameof(id));
        }

        return await _repository.GetByIdAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Delivery '{id}' was not found.");
    }

    private static DeliveryResponse MapToResponse(
        Delivery.Domain.Entities.Delivery delivery)
    {
        return new DeliveryResponse
        {
            Id = delivery.Id,
            DeliveryNumber = delivery.DeliveryNumber,
            RequisitionId = delivery.RequisitionId,
            IssuanceId = delivery.IssuanceId,
            Status = delivery.Status,
            PreparedByEmployeeId = delivery.PreparedByEmployeeId,
            DispatchedByEmployeeId = delivery.DispatchedByEmployeeId,
            CreatedAtUtc = delivery.CreatedAtUtc,
            ReadyForDispatchAtUtc = delivery.ReadyForDispatchAtUtc,
            DispatchedAtUtc = delivery.DispatchedAtUtc,
            Remarks = delivery.Remarks,
            Items = delivery.Items.Select(item => new DeliveryItemResponse
            {
                Id = item.Id,
                InventoryItemId = item.InventoryItemId,
                StorageLocationId = item.StorageLocationId,
                QuantityPrepared = item.QuantityPrepared
            }).ToList()
        };
    }
}