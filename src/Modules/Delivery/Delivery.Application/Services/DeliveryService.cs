using BuildingBlocks.Application.Security;
using Delivery.Application.Contracts;
using Delivery.Application.DTOs;
using Delivery.Application.Interfaces;
using Delivery.Domain.Entities;
using Delivery.Domain.Enums;
using Inventory.Application.DTOs;
using Inventory.Application.Services;
using DeliveryEntity = Delivery.Domain.Entities.Delivery;

namespace Delivery.Application.Services;

public sealed class DeliveryService(
    IDeliveryRepository repository,
    IInventoryService inventoryService,
    IRequisitionDeliveryLookup requisitionLookup,
    IDeliveryDispatchUnitOfWork dispatchUnitOfWork,
    IAccessContextProvider accessContextProvider,
    IDeliveryIssuanceLookup issuanceLookup,
    IProcessingDepartmentDirectory processingDepartmentDirectory,
    IDeliveryNotificationSink? notificationSink = null) : IDeliveryService
{
    private const string ReadPermission = "deliveries.read";
    private const string UpdatePermission = "deliveries.update";

    public async Task<bool> CanAccessAsync(CancellationToken cancellationToken = default)
    {
        var access = await accessContextProvider.GetAsync(cancellationToken);
        return await CanOperateAsync(access, ReadPermission, cancellationToken);
    }

    public async Task<DeliveryResponse> CreateAsync(
        CreateDeliveryRequest request,
        CancellationToken cancellationToken = default)
    {
        var employeeId = await RequireEmployeeAsync("deliveries.create", cancellationToken);
        if (request.RequestId == Guid.Empty || request.RequisitionId == Guid.Empty ||
            request.IssuanceId == Guid.Empty)
        {
            throw new ArgumentException("A request ID, requisition and formal issuance are required.");
        }

        var items = BuildItems(request);

        var result = await dispatchUnitOfWork.ExecuteAsync(async token =>
        {
            await repository.LockRequisitionAllocationsAsync(request.RequisitionId, token);
            var deliveries = await repository.GetByRequisitionIdAsync(request.RequisitionId, token);
            var existing = deliveries.SingleOrDefault(delivery => delivery.ClientRequestId == request.RequestId);
            if (existing is not null)
            {
                if (existing.IssuanceId != request.IssuanceId)
                    throw new InvalidOperationException("This request ID was already used for a different issuance.");

                return (Response: MapToResponse(existing), Created: false);
            }

            var requisition = await GetDeliverableRequisitionAsync(request.RequisitionId, token);
            var issuance = await GetIssuedSourceAsync(request.IssuanceId, request.RequisitionId, token);
            ValidateAllocation(items, issuance, requisition, deliveries, excludedDeliveryId: null);

            var number = $"DEL-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..32];
            var delivery = new DeliveryEntity(number, requisition.RequisitionId, employeeId,
                clientRequestId: request.RequestId);
            delivery.LinkToIssuance(issuance.IssuanceId);
            SetPreparation(delivery, employeeId, request, items);

            await repository.AddAsync(delivery, token);
            await repository.SaveChangesAsync(token);
            return (Response: MapToResponse(delivery, requisition, issuance), Created: true);
        }, cancellationToken);

        // A replay of the same request returns the committed delivery without
        // raising the notification again.
        if (result.Created)
        {
            await NotifyAsync(
                DeliveryNotificationKind.Created,
                result.Response,
                employeeId,
                detail: null,
                cancellationToken);
        }

        return result.Response;
    }

    public async Task<DeliveryResponse> UpdatePreparationAsync(
        Guid id,
        DeliveryPreparationRequest request,
        CancellationToken cancellationToken = default)
    {
        var employeeId = await RequireEmployeeAsync(UpdatePermission, cancellationToken);
        var items = BuildItems(request);

        var response = await WithLockedDeliveryAsync(id, async (delivery, token) =>
        {
            if (delivery.Status != DeliveryStatus.Preparing || delivery.IssuanceId is not Guid issuanceId)
                throw new InvalidOperationException("Only a Preparing delivery linked to an issuance can be edited.");

            var requisition = await GetDeliverableRequisitionAsync(delivery.RequisitionId, token);
            var issuance = await GetIssuedSourceAsync(issuanceId, delivery.RequisitionId, token);
            var deliveries = await repository.GetByRequisitionIdAsync(delivery.RequisitionId, token);
            ValidateAllocation(items, issuance, requisition, deliveries, delivery.Id);
            SetPreparation(delivery, employeeId, request, items);

            await repository.SaveChangesAsync(token);
            return MapToResponse(delivery, requisition, issuance);
        }, cancellationToken);

        await NotifyAsync(
            DeliveryNotificationKind.PreparationStarted,
            response,
            employeeId,
            detail: request.Remarks,
            cancellationToken);
        return response;
    }

    public async Task<DeliveryResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (!await CanAccessAsync(cancellationToken))
            return null;

        var delivery = await repository.GetByIdAsync(id, cancellationToken);
        if (delivery is null)
            return null;

        var requisitions = await requisitionLookup.GetDispatchReferencesAsync([delivery.RequisitionId], cancellationToken);
        var requisition = requisitions.GetValueOrDefault(delivery.RequisitionId);
        if (delivery.IssuanceId is not Guid issuanceId)
            return MapToResponse(delivery, requisition);

        var issuance = await issuanceLookup.GetIssuanceAsync(issuanceId, cancellationToken);
        if (issuance is null || issuance.RequisitionId != delivery.RequisitionId)
            return MapToResponse(delivery, requisition);

        var deliveries = await repository.GetByRequisitionIdAsync(delivery.RequisitionId, cancellationToken);
        var availability = MapAvailability(issuance, requisition, deliveries, delivery);
        return MapToResponse(delivery, requisition, issuance, availability);
    }

    public async Task<IReadOnlyList<DeliveryResponse>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        if (!await CanAccessAsync(cancellationToken))
            return [];

        var deliveries = await repository.GetAllAsync(cancellationToken);
        var requisitions = await requisitionLookup.GetDispatchReferencesAsync(
            deliveries.Select(delivery => delivery.RequisitionId).Distinct().ToArray(), cancellationToken);
        var issuanceIds = deliveries.Select(delivery => delivery.IssuanceId).OfType<Guid>().Distinct().ToArray();
        var issuances = (await issuanceLookup.GetIssuancesAsync(issuanceIds, cancellationToken))
            .ToDictionary(issuance => issuance.IssuanceId);

        return deliveries.Select(delivery => MapToResponse(delivery,
            requisitions.GetValueOrDefault(delivery.RequisitionId),
            delivery.IssuanceId is Guid id ? issuances.GetValueOrDefault(id) : null)).ToArray();
    }

    public async Task<IReadOnlyList<DeliveryIssuanceOption>> GetEligibleIssuancesAsync(
        CancellationToken cancellationToken = default)
    {
        await RequireEmployeeAsync("deliveries.create", cancellationToken);
        var issuances = await issuanceLookup.GetIssuancesAsync(null, cancellationToken);
        var requisitions = await requisitionLookup.GetDispatchReferencesAsync(
            issuances.Select(issuance => issuance.RequisitionId).Distinct().ToArray(), cancellationToken);
        var deliveriesByIssuance = (await repository.GetAllAsync(cancellationToken))
            .ToLookup(delivery => delivery.IssuanceId);

        var result = new List<DeliveryIssuanceOption>();
        foreach (var issuance in issuances)
        {
            if (!requisitions.TryGetValue(issuance.RequisitionId, out var requisition) ||
                !IsDeliverable(requisition))
                continue;

            var availability = MapAvailability(issuance, requisition, deliveriesByIssuance[issuance.IssuanceId]);
            if (availability.Items.Any(item => item.QuantityRemaining > 0))
                result.Add(availability.Reference);
        }

        return result;
    }

    public async Task<DeliveryIssuanceAvailability> GetIssuanceAvailabilityAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default)
    {
        await RequireEmployeeAsync("deliveries.create", cancellationToken);
        var issuance = await GetIssuedSourceAsync(issuanceId, requisitionId: null, cancellationToken);
        var requisitions = await requisitionLookup.GetDispatchReferencesAsync([issuance.RequisitionId], cancellationToken);
        if (!requisitions.TryGetValue(issuance.RequisitionId, out var requisition) || !IsDeliverable(requisition))
            throw new InvalidOperationException("The requisition is unavailable for delivery.");

        var deliveries = await repository.GetByRequisitionIdAsync(issuance.RequisitionId, cancellationToken);
        return MapAvailability(issuance, requisition, deliveries);
    }

    public async Task<DeliveryResponse> MarkReadyForDispatchAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var employeeId = await RequireEmployeeAsync(UpdatePermission, cancellationToken);
        var response = await WithLockedDeliveryAsync(id, async (delivery, token) =>
        {
            if (delivery.Status != DeliveryStatus.Preparing)
                throw new InvalidOperationException("Only a delivery being prepared can be marked ready for dispatch.");

            if (delivery.IssuanceId is Guid issuanceId)
                await ValidatePreparedDeliveryAsync(delivery, issuanceId, token);

            delivery.MarkReadyForDispatch(employeeId);
            await repository.SaveChangesAsync(token);
            return MapToResponse(delivery);
        }, cancellationToken);

        await NotifyAsync(
            DeliveryNotificationKind.ReadyForDispatch,
            response,
            employeeId,
            detail: null,
            cancellationToken);
        return response;
    }

    public async Task<DeliveryResponse> DispatchAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var employeeId = await RequireEmployeeAsync("deliveries.dispatch", cancellationToken);
        var response = await WithLockedDeliveryAsync(id, async (delivery, token) =>
        {
            if (delivery.Status != DeliveryStatus.ReadyForDispatch)
                throw new InvalidOperationException("Only deliveries ready for dispatch can be dispatched.");

            if (delivery.IssuanceId is Guid issuanceId)
            {
                // Formal issuance has already written the stock deduction.
                await ValidatePreparedDeliveryAsync(delivery, issuanceId, token);
            }
            else
            {
                // Keep the original transaction for historical, unlinked deliveries.
                await inventoryService.IssueStockAtLocationBatchAsync(new IssueStockAtLocationBatchRequest(
                    ReferenceNumber: delivery.DeliveryNumber,
                    Items: delivery.Items.Select(item => new IssueStockAtLocationBatchItemRequest(
                        item.InventoryItemId, item.StorageLocationId, item.QuantityPrepared)).ToArray(),
                    Remarks: $"Stock issued for delivery {delivery.DeliveryNumber}"), token);
            }

            delivery.Dispatch(employeeId);
            await repository.SaveChangesAsync(token);
            return MapToResponse(delivery);
        }, cancellationToken);

        await NotifyAsync(
            DeliveryNotificationKind.Dispatched,
            response,
            employeeId,
            detail: null,
            cancellationToken);
        return response;
    }

    public async Task CancelAsync(Guid id, string? remarks = null, CancellationToken cancellationToken = default)
    {
        var employeeId = await RequireEmployeeAsync("deliver.cancel", cancellationToken);
        var response = await WithLockedDeliveryAsync(id, async (delivery, token) =>
        {
            delivery.Cancel(remarks);
            await repository.SaveChangesAsync(token);
            return MapToResponse(delivery);
        }, cancellationToken);

        await NotifyAsync(
            DeliveryNotificationKind.Cancelled,
            response,
            employeeId,
            detail: remarks,
            cancellationToken);
    }

    private async Task NotifyAsync(
        DeliveryNotificationKind kind,
        DeliveryResponse delivery,
        Guid actorEmployeeId,
        string? detail,
        CancellationToken cancellationToken)
    {
        if (notificationSink is null)
            return;

        try
        {
            await notificationSink.NotifyAsync(
                new DeliveryNotification(
                    kind,
                    delivery.Id,
                    delivery.RequisitionId,
                    delivery.DeliveryNumber,
                    actorEmployeeId,
                    detail),
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // The delivery transition is already committed. Notification
            // delivery must never turn a successful operation into an error.
        }
    }

    private async Task<T> WithLockedDeliveryAsync<T>(
        Guid id,
        Func<DeliveryEntity, CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        if (id == Guid.Empty)
            throw new ArgumentException("A delivery ID is required.");

        var existing = await repository.GetByIdAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException($"Delivery '{id}' was not found.");

        return await dispatchUnitOfWork.ExecuteAsync(async token =>
        {
            if (existing.IsFulfillmentLinked)
                await repository.LockRequisitionAllocationsAsync(existing.RequisitionId, token);

            var delivery = await repository.GetByIdForDispatchAsync(id, token)
                ?? throw new KeyNotFoundException($"Delivery '{id}' was not found.");

            return await operation(delivery, token);
        }, cancellationToken);
    }

    private async Task<Guid> RequireEmployeeAsync(string permission, CancellationToken cancellationToken)
    {
        var access = await accessContextProvider.GetAsync(cancellationToken);
        if (access is null || !await CanOperateAsync(access, permission, cancellationToken))
        {
            throw new UnauthorizedAccessException(
                "Delivery operations require the System Administrator role or Processing Department membership, and the required permissions.");
        }

        return access.EmployeeId;
    }

    private async Task<bool> CanOperateAsync(
        AccessContext? access, string permission, CancellationToken cancellationToken)
    {
        if (access is null || !access.HasPermission(ReadPermission) || !access.HasPermission(permission))
            return false;

        if (access.IsSystemAdministrator)
            return true;

        return access.DepartmentId is Guid departmentId &&
            departmentId == await processingDepartmentDirectory.GetProcessingDepartmentIdAsync(cancellationToken);
    }

    private async Task ValidatePreparedDeliveryAsync(
        DeliveryEntity delivery, Guid issuanceId, CancellationToken cancellationToken)
    {
        if (delivery.PreparedByEmployeeId is not Guid employeeId || employeeId == Guid.Empty ||
            delivery.Items.Count == 0 || delivery.Items.Any(item => item.QuantityPrepared <= 0))
        {
            throw new InvalidOperationException("Complete delivery preparation before continuing.");
        }

        var requisition = await GetDeliverableRequisitionAsync(delivery.RequisitionId, cancellationToken);
        var issuance = await GetIssuedSourceAsync(issuanceId, delivery.RequisitionId, cancellationToken);
        var deliveries = await repository.GetByRequisitionIdAsync(delivery.RequisitionId, cancellationToken);
        ValidateAllocation(delivery.Items, issuance, requisition, deliveries, delivery.Id);
    }

    private async Task<RequisitionDeliverySource> GetDeliverableRequisitionAsync(
        Guid requisitionId, CancellationToken cancellationToken)
    {
        var requisition = await requisitionLookup.GetRequisitionAsync(requisitionId, cancellationToken)
            ?? throw new KeyNotFoundException($"Requisition '{requisitionId}' was not found.");

        if (!IsDeliverable(requisition))
            throw new InvalidOperationException(
                $"Requisition '{requisition.RequisitionNumber}' is currently '{requisition.Status}' and cannot be delivered.");

        return requisition;
    }

    private static bool IsDeliverable(RequisitionDeliverySource requisition) =>
        requisition.Status is "Approved" or "FulfillmentInProgress" or "Fulfilled";

    private async Task<DeliveryIssuanceSource> GetIssuedSourceAsync(
        Guid issuanceId, Guid? requisitionId, CancellationToken cancellationToken)
    {
        var issuance = await issuanceLookup.GetIssuanceAsync(issuanceId, cancellationToken)
            ?? throw new KeyNotFoundException($"Issuance '{issuanceId}' was not found.");

        if (requisitionId.HasValue && issuance.RequisitionId != requisitionId)
            throw new InvalidOperationException("The issuance does not belong to the selected requisition.");

        if (!string.Equals(issuance.Status, "Issued", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The delivery must reference an issued issuance document.");

        return issuance;
    }

    private static List<DeliveryItem> BuildItems(DeliveryPreparationRequest request)
    {
        if (request.Items is not { Count: > 0 })
            throw new ArgumentException("Select at least one delivery item.");

        var items = request.Items.Select(item =>
        {
            if (item is null)
                throw new ArgumentException("Each delivery line needs an item, storage location and quantity.");

            return new DeliveryItem(item.InventoryItemId, item.StorageLocationId, item.QuantityPrepared);
        }).ToList();
        if (items.DistinctBy(item => (item.InventoryItemId, item.StorageLocationId)).Count() != items.Count)
            throw new ArgumentException("Select each item and storage location only once.");

        return items;
    }

    private static void SetPreparation(DeliveryEntity delivery, Guid employeeId,
        DeliveryPreparationRequest request, IReadOnlyCollection<DeliveryItem> items) =>
        delivery.UpdatePreparation(employeeId, items, request.Remarks, request.PlannedDispatchDate,
            request.TransportMethod, request.VehicleDetails, request.TransportContact, request.DispatchRemarks);

    private static void ValidateAllocation(
        IReadOnlyCollection<DeliveryItem> items,
        DeliveryIssuanceSource issuance,
        RequisitionDeliverySource requisition,
        IEnumerable<DeliveryEntity> deliveries,
        Guid? excludedDeliveryId)
    {
        var allocated = deliveries.Where(delivery =>
            delivery.Id != excludedDeliveryId && delivery.Status != DeliveryStatus.Cancelled).ToArray();
        var issued = issuance.Lines.GroupBy(line => (line.InventoryItemId, line.StorageLocationId))
            .ToDictionary(group => group.Key, group => group.Sum(line => line.QuantityIssued));
        var reserved = GetReservedQuantities(allocated, issuance.IssuanceId);
        foreach (var item in items)
        {
            var key = (item.InventoryItemId, item.StorageLocationId);
            if (!issued.TryGetValue(key, out var issuedQuantity))
                throw new InvalidOperationException("Select an item and storage location from the linked issuance.");

            if (item.QuantityPrepared > issuedQuantity)
                throw new InvalidOperationException("The delivery quantity cannot exceed the issued quantity.");

            if (item.QuantityPrepared > issuedQuantity - reserved.GetValueOrDefault(key))
                throw new InvalidOperationException("The delivery quantity cannot exceed the remaining undelivered quantity.");
        }

        var requested = requisition.Items.GroupBy(item => item.InventoryItemId)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.QuantityRequested));
        var prepared = allocated.SelectMany(delivery => delivery.Items)
            .Concat(items).GroupBy(item => item.InventoryItemId);
        if (prepared.Any(group => group.Sum(item => item.QuantityPrepared) > requested.GetValueOrDefault(group.Key)))
            throw new InvalidOperationException("The combined delivery quantities cannot exceed the requisition quantities.");
    }

    private static Dictionary<(Guid ItemId, Guid LocationId), decimal> GetReservedQuantities(
        IEnumerable<DeliveryEntity> deliveries, Guid issuanceId, Guid? excludedDeliveryId = null) =>
        deliveries.Where(delivery => delivery.IssuanceId == issuanceId &&
                delivery.Id != excludedDeliveryId && delivery.Status != DeliveryStatus.Cancelled)
            .SelectMany(delivery => delivery.Items)
            .GroupBy(item => (item.InventoryItemId, item.StorageLocationId))
            .ToDictionary(group => group.Key, group => group.Sum(item => item.QuantityPrepared));

    private static DeliveryIssuanceAvailability MapAvailability(
        DeliveryIssuanceSource issuance,
        RequisitionDeliverySource? requisition,
        IEnumerable<DeliveryEntity> deliveries,
        DeliveryEntity? current = null)
    {
        var reserved = GetReservedQuantities(deliveries, issuance.IssuanceId, current?.Id);
        var prepared = current?.Items.ToDictionary(item => (item.InventoryItemId, item.StorageLocationId),
            item => item.QuantityPrepared);
        var lines = issuance.Lines.GroupBy(line => (line.InventoryItemId, line.StorageLocationId))
            .Select(group =>
            {
                var line = group.First();
                var issued = group.Sum(source => source.QuantityIssued);
                return new DeliveryIssuanceQuantity(line.InventoryItemId, line.StorageLocationId, line.ItemName,
                    line.UnitOfMeasure, line.StorageLocationCode, line.WarehouseName, issued,
                    Math.Max(0, issued - reserved.GetValueOrDefault(group.Key)),
                    prepared?.GetValueOrDefault(group.Key) ?? 0);
            }).ToArray();

        return new DeliveryIssuanceAvailability(new DeliveryIssuanceOption(issuance.IssuanceId,
            issuance.IssuanceNumber, issuance.RequisitionId, requisition?.RequisitionNumber,
            requisition?.DepartmentName, requisition?.FulfillmentId), issuance.Status, lines);
    }

    private static DeliveryResponse MapToResponse(
        DeliveryEntity delivery,
        RequisitionDeliverySource? requisition = null,
        DeliveryIssuanceSource? issuance = null,
        DeliveryIssuanceAvailability? availability = null) =>
        new()
        {
            Id = delivery.Id,
            DeliveryNumber = delivery.DeliveryNumber,
            RequisitionId = delivery.RequisitionId,
            RequisitionNumber = requisition?.RequisitionNumber,
            DepartmentName = requisition?.DepartmentName,
            IssuanceId = delivery.IssuanceId,
            IssuanceNumber = issuance?.IssuanceNumber,
            FulfillmentId = requisition?.FulfillmentId,
            Status = delivery.Status,
            PreparedByEmployeeId = delivery.PreparedByEmployeeId,
            ReadyForDispatchByEmployeeId = delivery.ReadyForDispatchByEmployeeId,
            DispatchedByEmployeeId = delivery.DispatchedByEmployeeId,
            CreatedAtUtc = delivery.CreatedAtUtc,
            ReadyForDispatchAtUtc = delivery.ReadyForDispatchAtUtc,
            DispatchedAtUtc = delivery.DispatchedAtUtc,
            Remarks = delivery.Remarks,
            PlannedDispatchDate = delivery.PlannedDispatchDate,
            TransportMethod = delivery.TransportMethod,
            VehicleDetails = delivery.VehicleDetails,
            TransportContact = delivery.TransportContact,
            DispatchRemarks = delivery.DispatchRemarks,
            IssuanceAvailability = availability,
            Items = delivery.Items.Select(item => new DeliveryItemResponse
            {
                Id = item.Id,
                InventoryItemId = item.InventoryItemId,
                StorageLocationId = item.StorageLocationId,
                QuantityPrepared = item.QuantityPrepared
            }).ToList()
        };
}
