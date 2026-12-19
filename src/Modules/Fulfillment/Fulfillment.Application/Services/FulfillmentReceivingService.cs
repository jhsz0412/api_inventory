using BuildingBlocks.Application.Security;
using Fulfillment.Application.Contracts;
using Fulfillment.Application.DTOs;
using Fulfillment.Application.Exceptions;
using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;

namespace Fulfillment.Application.Services;

public sealed class FulfillmentReceivingService(
    IReceivingRepository repository,
    IFulfillmentRepository fulfillments,
    IReceivingDeliverySource deliveries,
    IFulfillmentIssuanceUnitOfWork unitOfWork,
    IProcessingDepartmentDirectory processingDepartments,
    IAccessContextProvider accessContext,
    IFulfillmentOrganizationDirectory organization,
    IFulfillmentInventoryService inventory,
    IReceivingStockReturn stockReturns,
    IFulfillmentRequisitionSource requisitions)
{
    private const string ReadPermission = "fulfillment.read";
    private const string ReceivePermission = "fulfillment.receive";
    private const string ReturnPermission = "requisitions.returns.create";

    public async Task<IReadOnlyList<ReceivingDeliverySummary>> GetListAsync(CancellationToken token)
    {
        await RequireAccessAsync(ReadPermission, token);
        var rows = await deliveries.GetDispatchedAsync(token);
        var ledger = await repository.GetAsync(rows.Select(row => row.RequisitionId).Distinct().ToArray(), token);
        var receipts = ledger.Receipts.ToLookup(receipt => receipt.DeliveryId);
        var exceptions = ledger.Exceptions.ToLookup(exception => exception.DeliveryId);

        return rows.Select(row => Summarize(row, receipts[row.Id].SelectMany(receipt => receipt.Lines)
            .Sum(line => line.QuantityReceived), exceptions[row.Id])).ToArray();
    }

    public async Task<ReceivingDeliveryDetails> GetByIdAsync(Guid id, CancellationToken token)
    {
        await RequireAccessAsync(ReadPermission, token);
        var delivery = await GetDeliveryAsync(id, token);
        var issuance = await GetIssuanceAsync(delivery, token, requireIssued: false);
        return BuildDetails(delivery, issuance, await repository.GetAsync([delivery.RequisitionId], token));
    }

    public async Task<IReadOnlyList<ReceivingEmployee>> GetReceiversAsync(CancellationToken token)
    {
        await RequireAccessAsync(ReceivePermission, token);
        return await deliveries.GetActiveReceiversAsync(token);
    }

    public async Task<ReceivingDeliveryDetails> ReceiveAsync(
        Guid deliveryId, ReceiveDeliveryRequest request, CancellationToken cancellationToken, Guid? fulfillmentId = null)
    {
        var employee = await RequireAccessAsync(ReceivePermission, cancellationToken);
        var delivery = await GetDeliveryAsync(deliveryId, cancellationToken);
        if (fulfillmentId.HasValue && delivery.FulfillmentId != fulfillmentId.Value)
            throw new KeyNotFoundException("The delivery does not belong to the selected fulfillment.");

        await RecordReceiptAsync(delivery, request, employee, cancellationToken);
        return await GetByIdAsync(deliveryId, cancellationToken);
    }

    public async Task<IReadOnlyList<RequisitionReceiptDelivery>> GetRequisitionDeliveriesAsync(
        Guid requisitionId, CancellationToken token)
    {
        var (access, requisition) = await GetRequestingDepartmentAsync(requisitionId, token);
        var rows = await deliveries.GetDispatchedAsync(token, requisitionId);
        if (rows.Count == 0)
            return [];

        var fulfillment = await fulfillments.GetByRequisitionIdAsync(requisitionId, token);
        var canConfirm = access.EmployeeId == ReceiptRecipient(requisition) &&
            fulfillment?.Status is not (FulfillmentStatus.OnHold or FulfillmentStatus.Cancelled or FulfillmentStatus.Completed);
        var ledger = await repository.GetAsync([requisitionId], token);
        var result = new List<RequisitionReceiptDelivery>();

        foreach (var delivery in rows)
        {
            var issuance = await deliveries.GetIssuanceAsync(delivery.IssuanceId!.Value, token);
            if (issuance is null || issuance.RequisitionId != requisitionId)
                continue;

            var details = BuildDetails(delivery, issuance, ledger);
            result.Add(new RequisitionReceiptDelivery(delivery.Id, delivery.Number, details.Delivery.Status,
                canConfirm && issuance.Status == "Issued" && details.Items.Any(item => item.RemainingQuantity > 0),
                details.Items.Select(item => new RequisitionReceiptItem(item.Id, item.ItemName, item.UnitOfMeasure,
                    item.ExpectedQuantity, item.ReceivedQuantity, item.RemainingQuantity)).ToArray()));
        }

        return result;
    }

    public async Task ConfirmRequisitionReceiptAsync(Guid requisitionId, Guid deliveryId,
        ConfirmRequisitionReceiptRequest request, CancellationToken token)
    {
        var (access, requisition) = await GetRequestingDepartmentAsync(requisitionId, token);
        if (access.EmployeeId != ReceiptRecipient(requisition))
            throw new UnauthorizedAccessException("Only the requisition's receiving employee can confirm receipt.");

        var delivery = await deliveries.GetByIdAsync(deliveryId, token);
        if (delivery is null || delivery.RequisitionId != requisitionId)
            throw new KeyNotFoundException("The delivery was not found for this requisition.");

        EnsureDispatched(delivery);
        await RecordReceiptAsync(delivery,
            new ReceiveDeliveryRequest(request.RequestId, access.EmployeeId, request.Items, Remarks: null), access, token);
    }

    private async Task<(AccessContext Access, FulfillmentRequisitionSource Requisition)> GetRequestingDepartmentAsync(
        Guid requisitionId, CancellationToken token)
    {
        var access = await accessContext.GetAsync(token);
        if (access is null || !access.HasPermission("requisitions.read"))
            throw new UnauthorizedAccessException("Requisition read permission is required.");

        var requisition = await requisitions.GetRequisitionAsync(requisitionId, token);
        if (requisition is null || access.DepartmentId != requisition.DepartmentId ||
            requisition.Status is not ("Approved" or "FulfillmentInProgress" or "Fulfilled"))
            throw new KeyNotFoundException("The requisition was not found for receiving.");

        return (access, requisition);
    }

    private static Guid ReceiptRecipient(FulfillmentRequisitionSource requisition) =>
        requisition.ReceivedByEmployeeId ?? requisition.RequestedByEmployeeId;

    private async Task RecordReceiptAsync(ReceivingDelivery delivery, ReceiveDeliveryRequest request,
        AccessContext employee, CancellationToken cancellationToken)
    {
        var deliveryId = delivery.Id;
        RequireRequestId(request.RequestId);
        if (request.Items is not { Count: > 0 } ||
            request.Items.Any(item => item is null || item.DeliveryItemId == Guid.Empty || !IsQuantity(item.QuantityReceived)) ||
            request.Items.Select(item => item.DeliveryItemId).Distinct().Count() != request.Items.Count)
        {
            throw new ArgumentException("Enter a positive quantity with up to four decimal places for each selected delivery line.");
        }

        if (request.ReceivedByEmployeeId == Guid.Empty)
            throw new ArgumentException("Select the employee who actually received the items.");

        var remarks = Normalize(request.Remarks);
        await unitOfWork.ExecuteAsync(delivery.RequisitionId, async token =>
        {
            var ledger = await repository.GetAsync([delivery.RequisitionId], token);
            var existing = ledger.Receipts.SingleOrDefault(receipt =>
                receipt.DeliveryId == deliveryId && receipt.RequestId == request.RequestId);
            if (existing is not null)
            {
                if (existing.ReceivedByEmployeeId != request.ReceivedByEmployeeId || existing.Remarks != remarks ||
                    !GetReceiptItems(existing).OrderBy(line => line.DeliveryItemId)
                        .SequenceEqual(request.Items.OrderBy(line => line.DeliveryItemId)))
                {
                    throw new FulfillmentConflictException("This receipt request ID was already used for different details.");
                }

                return true;
            }

            var receiver = await GetReceiverAsync(request.ReceivedByEmployeeId, token);
            var issuance = await GetIssuanceAsync(delivery, token);
            var fulfillment = await fulfillments.GetByRequisitionIdAsync(delivery.RequisitionId, token);
            if (fulfillment?.Status is FulfillmentStatus.OnHold or FulfillmentStatus.Cancelled)
                throw new FulfillmentConflictException("This fulfillment cannot record receipts in its current status.");

            var lines = AllocateReceipt(delivery, issuance, ledger, request.Items, fulfillment);
            var previousQuantity = LinesForDelivery(ledger, deliveryId).Sum(line => line.QuantityReceived);
            var expected = delivery.Items.Sum(item => item.QuantityDispatched);
            var receipt = new DeliveryReceipt
            {
                RequestId = request.RequestId, DeliveryId = deliveryId, RequisitionId = delivery.RequisitionId,
                IssuanceId = issuance.Id, RecordedByEmployeeId = employee.EmployeeId, ReceivedByEmployeeId = receiver.Id,
                ReceiverDepartmentId = receiver.DepartmentId, ReceiverName = receiver.Name,
                ReceiverDepartment = receiver.Department, PreviousStatus = GetProgress(expected, previousQuantity),
                NewStatus = GetProgress(expected, previousQuantity + lines.Sum(line => line.QuantityReceived)),
                Remarks = remarks, Lines = lines
            };
            repository.Add(receipt);

            if (fulfillment is not null)
            {
                var totals = lines.GroupBy(line => line.RequisitionItemId)
                    .ToDictionary(group => group.Key, group => group.Sum(line => line.QuantityReceived));
                foreach (var (itemId, quantity) in totals)
                {
                    var item = fulfillment.GetItem(itemId);
                    AddEvent(fulfillment, employee, FulfillmentEventType.ItemsReceived, receipt.Id, remarks,
                        item.RequisitionItemId, item.InventoryItemId, item.ReceivedQuantity, item.ReceivedQuantity + quantity);
                }

                fulfillment.RecordReceived(totals, receiver.Id, allowCompletion: !HasOpenExceptions(ledger.Exceptions));
                if (fulfillment.Status == FulfillmentStatus.Completed)
                    AddCompletionEvent(fulfillment, employee, receipt.Id);
            }

            await repository.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    public async Task<ReceivingDeliveryDetails> RecordExceptionAsync(
        Guid deliveryId, RecordReceivingExceptionRequest request, CancellationToken cancellationToken)
    {
        var employee = await RequireAccessAsync(ReceivePermission, cancellationToken);
        RequireRequestId(request.RequestId);
        if (!Enum.TryParse<ReceivingDiscrepancyType>(request.Type, true, out var type) || !Enum.IsDefined(type))
            throw new ArgumentException("Select a valid discrepancy type.");

        if (!IsQuantity(request.Quantity) && !(type == ReceivingDiscrepancyType.Other && request.Quantity == 0))
            throw new ArgumentException("Enter a valid discrepancy quantity with up to four decimal places.");

        var description = RequireText(request.Description, "A discrepancy description is required.");
        var delivery = await GetDeliveryAsync(deliveryId, cancellationToken);
        var item = GetItem(delivery, request.DeliveryItemId);

        await unitOfWork.ExecuteAsync(delivery.RequisitionId, async token =>
        {
            var ledger = await repository.GetAsync([delivery.RequisitionId], token);
            var existing = ledger.Exceptions.SingleOrDefault(exception =>
                exception.DeliveryId == deliveryId && exception.RequestId == request.RequestId);
            if (existing is not null)
            {
                if (existing.DeliveryItemId != item.Id || existing.Type != type ||
                    existing.DiscrepancyQuantity != request.Quantity || existing.Description != description)
                {
                    throw new FulfillmentConflictException("This discrepancy request ID was already used for different details.");
                }

                return true;
            }

            await GetIssuanceAsync(delivery, token);
            var received = LinesForDelivery(ledger, deliveryId).Where(line => line.DeliveryItemId == item.Id)
                .Sum(line => line.QuantityReceived);
            var maximum = type == ReceivingDiscrepancyType.MissingQuantity
                ? item.QuantityDispatched - received
                : item.QuantityDispatched;
            if (request.Quantity > maximum)
                throw new FulfillmentConflictException($"The discrepancy quantity exceeds the allowed quantity of {maximum}.");

            var exception = new DeliveryReceivingException
            {
                RequestId = request.RequestId, DeliveryId = deliveryId, RequisitionId = delivery.RequisitionId,
                DeliveryItemId = item.Id, Type = type, ExpectedQuantity = item.QuantityDispatched,
                ReceivedQuantity = received, DiscrepancyQuantity = request.Quantity,
                Description = description, RecordedByEmployeeId = employee.EmployeeId
            };
            repository.Add(exception);

            var fulfillment = await fulfillments.GetByRequisitionIdAsync(delivery.RequisitionId, token);
            if (fulfillment is not null)
            {
                fulfillment.ReconcileReceivingCompletion(allowCompletion: false);
                AddEvent(fulfillment, employee, FulfillmentEventType.ReceivingDiscrepancyReported,
                    exception.Id, description, inventoryItemId: item.InventoryItemId);
            }

            await repository.SaveChangesAsync(token);
            return true;
        }, cancellationToken);

        return await GetByIdAsync(deliveryId, cancellationToken);
    }

    public Task<ReceivingDeliveryDetails> ReviewExceptionAsync(
        Guid deliveryId, Guid exceptionId, ReviewReceivingExceptionRequest request, CancellationToken token) =>
        ChangeExceptionAsync(deliveryId, exceptionId, request.RequestId, resolution: null, token);

    public Task<ReceivingDeliveryDetails> ResolveExceptionAsync(
        Guid deliveryId, Guid exceptionId, ResolveReceivingExceptionRequest request, CancellationToken token) =>
        ChangeExceptionAsync(deliveryId, exceptionId, request.RequestId, request, token);

    public async Task<ReceivingDeliveryDetails> ReturnAsync(
        Guid deliveryId, RecordDeliveryReturnRequest request, CancellationToken cancellationToken)
    {
        var employee = await RequireAccessAsync(ReturnPermission, cancellationToken);
        RequireRequestId(request.RequestId);
        if (!IsQuantity(request.Quantity))
            throw new ArgumentException("Enter a positive return quantity with up to four decimal places.");

        if (request.RestoreStock && request.StorageLocationId is null)
            throw new ArgumentException("Select a storage location to restore stock.");

        var reason = RequireText(request.Reason, "A return reason is required.");
        var delivery = await GetDeliveryAsync(deliveryId, cancellationToken);
        var item = GetItem(delivery, request.DeliveryItemId);

        await unitOfWork.ExecuteAsync(delivery.RequisitionId, async token =>
        {
            var ledger = await repository.GetAsync([delivery.RequisitionId], token);
            var existing = ledger.Returns.SingleOrDefault(returned =>
                returned.DeliveryId == deliveryId && returned.RequestId == request.RequestId);
            if (existing is not null)
            {
                if (existing.DeliveryItemId != item.Id || existing.QuantityReturned != request.Quantity ||
                    existing.Reason != reason || existing.StorageLocationId != request.StorageLocationId ||
                    existing.WarehouseReturnId.HasValue != request.RestoreStock)
                {
                    throw new FulfillmentConflictException("This return request ID was already used for different details.");
                }

                return true;
            }

            var issuance = await GetIssuanceAsync(delivery, token);
            var receipts = ledger.Receipts.Where(receipt => receipt.DeliveryId == deliveryId)
                .OrderBy(receipt => receipt.ReceivedAtUtc).ThenBy(receipt => receipt.Id)
                .SelectMany(receipt => receipt.Lines.Where(line => line.DeliveryItemId == item.Id)
                    .OrderBy(line => line.IssuanceItemId)).ToArray();
            var alreadyReturned = ledger.Returns.Where(returned =>
                    returned.DeliveryId == deliveryId && returned.DeliveryItemId == item.Id)
                .Sum(returned => returned.QuantityReturned);
            if (request.Quantity > receipts.Sum(line => line.QuantityReceived) - alreadyReturned)
                throw new FulfillmentConflictException("The return exceeds the received quantity still available to return.");

            var location = request.StorageLocationId is Guid locationId
                ? await inventory.GetStorageLocationAsync(locationId, token)
                : null;
            if (request.StorageLocationId.HasValue && location?.IsActive != true)
                throw new ArgumentException("Select a valid, active storage location.");

            var returned = new DeliveryReceivingReturn
            {
                RequestId = request.RequestId, DeliveryId = deliveryId, DeliveryItemId = item.Id,
                RequisitionId = delivery.RequisitionId, IssuanceId = issuance.Id,
                QuantityReturned = request.Quantity, Reason = reason, ProcessedByEmployeeId = employee.EmployeeId,
                StorageLocationId = location?.StorageLocationId,
                StorageLocationLabel = location is null ? null : $"{location.WarehouseName} / {location.Code}"
            };
            if (request.RestoreStock && location is not null)
            {
                var quantities = AllocateReturn(receipts, alreadyReturned, request.Quantity);
                var stockReturn = await stockReturns.RestockAsync(issuance.Id, returned.Id, location.StorageLocationId,
                    reason, quantities, token);
                returned.RecordStockReceipt(stockReturn.Id, stockReturn.Number);
            }

            repository.Add(returned);
            var fulfillment = await fulfillments.GetByRequisitionIdAsync(delivery.RequisitionId, token);
            if (fulfillment is not null)
            {
                AddEvent(fulfillment, employee, FulfillmentEventType.DeliveryReturnRecorded,
                    returned.Id, reason, inventoryItemId: item.InventoryItemId,
                    previousQuantity: alreadyReturned, newQuantity: alreadyReturned + request.Quantity);
            }

            await repository.SaveChangesAsync(token);
            return true;
        }, cancellationToken);

        return await GetByIdAsync(deliveryId, cancellationToken);
    }

    private async Task<ReceivingDeliveryDetails> ChangeExceptionAsync(
        Guid deliveryId, Guid exceptionId, Guid requestId, ResolveReceivingExceptionRequest? resolution,
        CancellationToken cancellationToken)
    {
        var employee = await RequireAccessAsync(ReceivePermission, cancellationToken);
        RequireRequestId(requestId);
        var delivery = await GetDeliveryAsync(deliveryId, cancellationToken);
        var remarks = resolution is null ? null : RequireText(resolution.Remarks, "Resolution remarks are required.");
        var action = resolution is null ? null : RequireText(resolution.ActionTaken, "Describe the action taken.");

        await unitOfWork.ExecuteAsync(delivery.RequisitionId, async token =>
        {
            var ledger = await repository.GetAsync([delivery.RequisitionId], token);
            var exception = ledger.Exceptions.SingleOrDefault(entry => entry.Id == exceptionId && entry.DeliveryId == deliveryId)
                ?? throw new KeyNotFoundException("The receiving exception was not found.");

            if (resolution is null && exception.ReviewRequestId == requestId)
                return true;

            if (resolution is not null && exception.ResolutionRequestId == requestId)
            {
                if (exception.ResolutionRemarks != remarks || exception.ActionTaken != action ||
                    exception.RelatedReturnId != resolution.RelatedReturnId)
                {
                    throw new FulfillmentConflictException("This resolution request ID was already used for different details.");
                }

                return true;
            }

            var expectedStatus = resolution is null ? ReceivingExceptionStatus.Open : ReceivingExceptionStatus.UnderReview;
            if (exception.Status != expectedStatus)
                throw new FulfillmentConflictException("The exception status has changed. Reload it before taking action.");

            if (resolution?.RelatedReturnId is Guid returnId && !ledger.Returns.Any(returned =>
                    returned.Id == returnId && returned.DeliveryId == deliveryId &&
                    returned.DeliveryItemId == exception.DeliveryItemId))
            {
                throw new ArgumentException("The related return must belong to the same delivery item.");
            }

            var item = GetItem(delivery, exception.DeliveryItemId);
            if (resolution is null)
                exception.StartReview(requestId, employee.EmployeeId);
            else
                exception.Resolve(requestId, employee.EmployeeId, remarks!, action!, resolution.RelatedReturnId);

            var fulfillment = await fulfillments.GetByRequisitionIdAsync(delivery.RequisitionId, token);
            if (fulfillment is not null)
            {
                var eventType = resolution is null ? FulfillmentEventType.ReceivingDiscrepancyUnderReview
                    : FulfillmentEventType.ReceivingDiscrepancyResolved;
                AddEvent(fulfillment, employee, eventType, exception.Id, remarks, inventoryItemId: item.InventoryItemId);
                if (fulfillment.ReconcileReceivingCompletion(allowCompletion: !HasOpenExceptions(ledger.Exceptions)))
                    AddCompletionEvent(fulfillment, employee, exception.Id);
            }

            await repository.SaveChangesAsync(token);
            return true;
        }, cancellationToken);

        return await GetByIdAsync(deliveryId, cancellationToken);
    }

    private async Task<AccessContext> RequireAccessAsync(string permission, CancellationToken token)
    {
        var access = await accessContext.GetAsync(token);
        if (access is null || !access.HasPermission(ReadPermission) || !access.HasPermission(permission) ||
            (permission == ReturnPermission && !access.HasPermission(ReceivePermission)))
        {
            throw new UnauthorizedAccessException("The required Receiving & Exceptions permission is missing.");
        }

        if (!access.IsSystemAdministrator && (access.DepartmentId is not Guid department ||
            department != await processingDepartments.GetProcessingDepartmentIdAsync(token)))
        {
            throw new UnauthorizedAccessException("Receiving & Exceptions requires the System Administrator role or Processing Department membership.");
        }

        return access;
    }

    private async Task<ReceivingDelivery> GetDeliveryAsync(Guid id, CancellationToken token)
    {
        var delivery = await deliveries.GetByIdAsync(id, token)
            ?? throw new KeyNotFoundException("The delivery was not found.");
        EnsureDispatched(delivery);
        return delivery;
    }

    private static void EnsureDispatched(ReceivingDelivery delivery)
    {
        if (!delivery.IsDispatched || !delivery.DispatchedAtUtc.HasValue || !delivery.IssuanceId.HasValue)
            throw new FulfillmentConflictException("Receiving requires a dispatched delivery linked to a formal issuance.");
    }

    private async Task<ReceivingIssuance> GetIssuanceAsync(
        ReceivingDelivery delivery, CancellationToken token, bool requireIssued = true)
    {
        var issuance = await deliveries.GetIssuanceAsync(delivery.IssuanceId!.Value, token);
        if (issuance is null || issuance.RequisitionId != delivery.RequisitionId || (requireIssued && issuance.Status != "Issued"))
            throw new FulfillmentConflictException("The delivery's linked issuance is unavailable or is no longer issued.");

        return issuance;
    }

    private async Task<ReceivingEmployee> GetReceiverAsync(Guid id, CancellationToken token)
    {
        var employees = await organization.GetEmployeesAsync([id], token);
        if (!employees.TryGetValue(id, out var receiver) || !receiver.IsActive)
            throw new ArgumentException("Select an active receiving employee.");

        var departments = await organization.GetDepartmentsAsync([receiver.DepartmentId], token);
        if (!departments.TryGetValue(receiver.DepartmentId, out var department) || !department.IsActive)
            throw new ArgumentException("The receiving employee must belong to an active department.");

        return new ReceivingEmployee(receiver.EmployeeId, receiver.FullName, department.DepartmentId, department.Name);
    }

    private static ReceivingDeliveryLine GetItem(ReceivingDelivery delivery, Guid id) =>
        delivery.Items.SingleOrDefault(item => item.Id == id)
            ?? throw new ArgumentException("Select an item from this delivery.");

    private static List<DeliveryReceiptLine> AllocateReceipt(
        ReceivingDelivery delivery, ReceivingIssuance issuance, ReceivingLedger ledger,
        IReadOnlyList<ReceiveDeliveryItem> requests, FulfillmentRecord? fulfillment)
    {
        var receivedByDeliveryLine = LinesForDelivery(ledger, delivery.Id).GroupBy(line => line.DeliveryItemId)
            .ToDictionary(group => group.Key, group => group.Sum(line => line.QuantityReceived));
        var receivedByIssuanceLine = ledger.Receipts.Where(receipt => receipt.IssuanceId == issuance.Id)
            .SelectMany(receipt => receipt.Lines).GroupBy(line => line.IssuanceItemId)
            .ToDictionary(group => group.Key, group => group.Sum(line => line.QuantityReceived));
        var outstanding = fulfillment?.Items.ToDictionary(item => item.RequisitionItemId,
            item => item.OutstandingToReceiveQuantity);

        var result = new List<DeliveryReceiptLine>();
        foreach (var request in requests)
        {
            var item = GetItem(delivery, request.DeliveryItemId);
            if (request.QuantityReceived > item.QuantityDispatched - receivedByDeliveryLine.GetValueOrDefault(item.Id))
                throw new FulfillmentConflictException("The received quantity exceeds the remaining dispatched quantity.");

            var remaining = request.QuantityReceived;
            var candidates = issuance.Lines.Where(line => line.InventoryItemId == item.InventoryItemId &&
                line.StorageLocationId == item.StorageLocationId).OrderBy(line => line.Id);

            foreach (var candidate in candidates)
            {
                var capacity = candidate.QuantityIssued - receivedByIssuanceLine.GetValueOrDefault(candidate.Id);
                if (outstanding is not null)
                    capacity = Math.Min(capacity, outstanding.GetValueOrDefault(candidate.RequisitionItemId));

                var quantity = Math.Min(capacity, remaining);
                if (quantity <= 0)
                    continue;

                result.Add(new DeliveryReceiptLine
                {
                    DeliveryItemId = item.Id, IssuanceItemId = candidate.Id,
                    RequisitionItemId = candidate.RequisitionItemId, QuantityReceived = quantity
                });
                receivedByIssuanceLine[candidate.Id] = receivedByIssuanceLine.GetValueOrDefault(candidate.Id) + quantity;
                if (outstanding is not null)
                    outstanding[candidate.RequisitionItemId] -= quantity;

                remaining -= quantity;
                if (remaining == 0)
                    break;
            }

            if (remaining > 0)
                throw new FulfillmentConflictException("The receipt exceeds the linked issuance or the fulfillment quantity still awaiting receipt.");
        }

        return result;
    }

    private static Dictionary<Guid, decimal> AllocateReturn(
        IReadOnlyList<DeliveryReceiptLine> receipts, decimal alreadyReturned, decimal requestedQuantity)
    {
        var result = new Dictionary<Guid, decimal>();
        foreach (var receipt in receipts)
        {
            var previous = Math.Min(alreadyReturned, receipt.QuantityReceived);
            alreadyReturned -= previous;
            var quantity = Math.Min(requestedQuantity, receipt.QuantityReceived - previous);
            if (quantity <= 0)
                continue;

            result[receipt.IssuanceItemId] = result.GetValueOrDefault(receipt.IssuanceItemId) + quantity;
            requestedQuantity -= quantity;
            if (requestedQuantity == 0)
                break;
        }

        return result;
    }

    private static IEnumerable<DeliveryReceiptLine> LinesForDelivery(ReceivingLedger ledger, Guid id) =>
        ledger.Receipts.Where(receipt => receipt.DeliveryId == id).SelectMany(receipt => receipt.Lines);

    private static IReadOnlyList<ReceiveDeliveryItem> GetReceiptItems(DeliveryReceipt receipt) =>
        receipt.Lines.GroupBy(line => line.DeliveryItemId)
            .Select(group => new ReceiveDeliveryItem(group.Key, group.Sum(line => line.QuantityReceived))).ToArray();

    private static bool HasOpenExceptions(IEnumerable<DeliveryReceivingException> exceptions) =>
        exceptions.Any(exception => exception.Status != ReceivingExceptionStatus.Resolved);

    private static ReceivingDeliverySummary Summarize(
        ReceivingDelivery delivery, decimal received, IEnumerable<DeliveryReceivingException> exceptions)
    {
        var expected = delivery.Items.Sum(item => item.QuantityDispatched);
        var counts = exceptions.ToLookup(exception => exception.Status);
        return new ReceivingDeliverySummary(delivery.Id, delivery.Number, delivery.RequisitionId,
            delivery.RequisitionNumber, delivery.RequestingDepartment, delivery.FulfillmentId,
            delivery.DispatchedAtUtc!.Value, GetProgress(expected, received), expected, received, expected - received,
            counts[ReceivingExceptionStatus.Open].Count(), counts[ReceivingExceptionStatus.UnderReview].Count(),
            counts[ReceivingExceptionStatus.Resolved].Count());
    }

    private static ReceivingDeliveryDetails BuildDetails(
        ReceivingDelivery delivery, ReceivingIssuance issuance, ReceivingLedger ledger)
    {
        var receipts = ledger.Receipts.Where(receipt => receipt.DeliveryId == delivery.Id)
            .OrderByDescending(receipt => receipt.ReceivedAtUtc).ToArray();
        var exceptions = ledger.Exceptions.Where(exception => exception.DeliveryId == delivery.Id)
            .OrderByDescending(exception => exception.RecordedAtUtc).ToArray();
        var returns = ledger.Returns.Where(returned => returned.DeliveryId == delivery.Id)
            .OrderByDescending(returned => returned.ReturnedAtUtc).ToArray();
        var quantities = receipts.SelectMany(receipt => receipt.Lines).ToLookup(line => line.DeliveryItemId);

        var items = delivery.Items.Select(item =>
        {
            var source = issuance.Lines.FirstOrDefault(line =>
                line.InventoryItemId == item.InventoryItemId && line.StorageLocationId == item.StorageLocationId);
            var received = quantities[item.Id].Sum(line => line.QuantityReceived);
            return new ReceivingItemDetails(item.Id, item.InventoryItemId, source?.ItemName, source?.UnitOfMeasure,
                source?.LocationCode, item.QuantityDispatched, received, item.QuantityDispatched - received,
                returns.Where(returned => returned.DeliveryItemId == item.Id).Sum(returned => returned.QuantityReturned));
        }).ToArray();

        return new ReceivingDeliveryDetails(Summarize(delivery, items.Sum(item => item.ReceivedQuantity), exceptions),
            issuance.Id, issuance.Number, items, receipts.Select(receipt => new DeliveryReceiptDetails(
                receipt.Id, receipt.RecordedByEmployeeId, receipt.ReceivedByEmployeeId, receipt.ReceiverDepartmentId,
                receipt.ReceiverName, receipt.ReceiverDepartment, receipt.PreviousStatus, receipt.NewStatus,
                receipt.ReceivedAtUtc, receipt.Remarks, GetReceiptItems(receipt))).ToArray(),
            exceptions.Select(exception => new ReceivingExceptionDetails(
                exception.Id, exception.DeliveryItemId, exception.Type.ToString(), exception.Status.ToString(),
                exception.ExpectedQuantity, exception.ReceivedQuantity, exception.DiscrepancyQuantity, exception.Description,
                exception.RecordedByEmployeeId, exception.RecordedAtUtc, exception.ReviewedByEmployeeId,
                exception.ReviewedAtUtc, exception.ResolvedByEmployeeId, exception.ResolvedAtUtc,
                exception.ResolutionRemarks, exception.ActionTaken, exception.RelatedReturnId,
                returns.FirstOrDefault(returned => returned.Id == exception.RelatedReturnId)?.WarehouseReturnNumber)).ToArray(),
            returns.Select(returned => new ReceivingReturnDetails(
                returned.Id, returned.DeliveryItemId, returned.QuantityReturned, returned.Reason,
                returned.ProcessedByEmployeeId, returned.ReturnedAtUtc, returned.StorageLocationId,
                returned.StorageLocationLabel, returned.WarehouseReturnId, returned.WarehouseReturnNumber)).ToArray());
    }

    private static string GetProgress(decimal expected, decimal received) =>
        received == 0 ? "PendingReceiving" : received < expected ? "PartiallyReceived" : "Received";

    private static bool IsQuantity(decimal quantity) =>
        quantity > 0 && quantity <= 99999999999999.9999m && decimal.Round(quantity, 4) == quantity;

    private static void RequireRequestId(Guid requestId)
    {
        if (requestId == Guid.Empty)
            throw new ArgumentException("A request ID is required.");
    }

    private static string? Normalize(string? value)
    {
        var text = value?.Trim();
        if (text?.Length > 500)
            throw new ArgumentException("Remarks must be at most 500 characters.");

        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static string RequireText(string? value, string message) =>
        Normalize(value) ?? throw new ArgumentException(message);

    private static void AddEvent(FulfillmentRecord record, AccessContext employee, FulfillmentEventType type,
        Guid referenceId, string? remarks, Guid? requisitionItemId = null, Guid? inventoryItemId = null,
        decimal? previousQuantity = null, decimal? newQuantity = null) =>
        record.AddEvent(new FulfillmentEvent(record.Id, record.RequisitionId, type, employee.EmployeeId,
            employee.DepartmentId, requisitionItemId, inventoryItemId, previousQuantity, newQuantity,
            referenceId.ToString("D"), remarks));

    private static void AddCompletionEvent(FulfillmentRecord record, AccessContext employee, Guid referenceId) =>
        AddEvent(record, employee, FulfillmentEventType.FulfillmentCompleted, referenceId,
            "All approved quantities were received and receiving exceptions were resolved.");
}
