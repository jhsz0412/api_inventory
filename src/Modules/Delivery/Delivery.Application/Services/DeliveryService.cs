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

    public DeliveryService(
        IDeliveryRepository repository,
        IInventoryService inventoryService,
        IRequisitionDeliveryLookup requisitionLookup,
        IDeliveryDispatchUnitOfWork dispatchUnitOfWork)
    {
        _repository = repository;
        _inventoryService = inventoryService;
        _requisitionLookup = requisitionLookup;
        _dispatchUnitOfWork = dispatchUnitOfWork;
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

        if (!DeliverableRequisitionStatuses.Contains(requisition.Status))
        {
            throw new InvalidOperationException(
                $"A delivery can only be prepared for an approved requisition. " +
                $"Requisition '{requisition.RequisitionNumber}' is currently " +
                $"'{requisition.Status}'.");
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

        var deliveryNumber =
            $"DEL-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..32];

        var delivery = new Delivery.Domain.Entities.Delivery(
            deliveryNumber,
            request.RequisitionId,
            request.PreparedByEmployeeId,
            request.Remarks);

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
        var delivery = await _repository.GetByIdAsync(
            id,
            cancellationToken);

        return delivery is null ? null : MapToResponse(delivery);
    }

    public async Task<IReadOnlyList<DeliveryResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var deliveries = await _repository.GetAllAsync(cancellationToken);

        return deliveries.Select(MapToResponse).ToList();
    }

    public async Task<DeliveryResponse> MarkReadyForDispatchAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var delivery = await GetDeliveryOrThrowAsync(
            id,
            cancellationToken);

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

        // The status check, the stock deduction and the status save belong to
        // one operation. They are written through two module DbContexts, so
        // the unit of work puts both into one database transaction. If either
        // side fails, neither change is committed.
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
        var delivery = await GetDeliveryOrThrowAsync(
            id,
            cancellationToken);

        delivery.Cancel(remarks);

        await _repository.SaveChangesAsync(cancellationToken);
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