using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;

namespace Requisitions.Application.Services;

public sealed class RequisitionService : IRequisitionService
{
    private const string ApprovedPpmpStatus = "Approved";

    private readonly IRequisitionRepository _repository;
    private readonly IRequisitionInventoryService _inventoryService;
    private readonly IRequisitionPpmpService _ppmpService;

    public RequisitionService(
        IRequisitionRepository repository,
        IRequisitionInventoryService inventoryService,
        IRequisitionPpmpService ppmpService)
    {
        _repository = repository;
        _inventoryService = inventoryService;
        _ppmpService = ppmpService;
    }

    public async Task<RequisitionResponse> CreateAsync(
        CreateRequisitionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var isFiscalYearOpen = await _ppmpService.IsFiscalYearOpenAsync(
            request.FiscalYearId,
            cancellationToken);

        if (isFiscalYearOpen is null)
            throw new KeyNotFoundException(
                $"Fiscal year '{request.FiscalYearId}' was not found.");

        if (!isFiscalYearOpen.Value)
            throw new InvalidOperationException(
                "Requisitions cannot be created for a closed fiscal year.");

        var requisition = new Requisition(
            request.RequestedByEmployeeId,
            request.DepartmentId,
            request.FiscalYearId,
            request.Purpose);

        var now = DateTime.UtcNow;
        var sequence = await _repository.GetNextMonthlySequenceAsync(
            now.Year,
            now.Month,
            cancellationToken);

        var requisitionNumber =
            $"REQ-{now:yyyyMM}-{sequence:D4}";

        requisition.AssignRequisitionNumber(requisitionNumber);

        await _repository.AddAsync(requisition, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);

        return MapToResponse(requisition);
    }

    public async Task<RequisitionResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var requisition = await _repository.GetByIdAsync(
            id,
            cancellationToken);

        return requisition is null
            ? null
            : MapToResponse(requisition);
    }

    public async Task<IReadOnlyCollection<RequisitionResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var requisitions = await _repository.GetAllAsync(
            cancellationToken);

        return requisitions
            .Select(MapToResponse)
            .ToArray();
    }

    public async Task<RequisitionResponse?> AddItemAsync(
        Guid requisitionId,
        AddRequisitionItemRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        ValidatePpmpItemRequest(
            request.PPMPItemId,
            request.InventoryItemId,
            request.QuantityRequested);

        return await _repository.ExecuteWithPpmpAllocationLocksAsync(
            [request.PPMPItemId],
            async lockedCancellationToken =>
            {
                var requisition = await _repository.GetByIdAsync(
                    requisitionId,
                    lockedCancellationToken);

                if (requisition is null)
                    return null;

                if (requisition.Status != RequisitionStatus.Draft)
                    throw new InvalidOperationException(
                        "Items can only be added to draft requisitions.");

                var inventoryItem = await _inventoryService.GetItemAsync(
                    request.InventoryItemId,
                    lockedCancellationToken);

                if (inventoryItem is null)
                    throw new KeyNotFoundException(
                        $"Inventory item '{request.InventoryItemId}' was not found.");

                if (!inventoryItem.IsActive)
                    throw new InvalidOperationException(
                        $"Inventory item '{inventoryItem.ItemCode}' is inactive " +
                        "and cannot be added to a requisition.");

                var ppmpItem = await GetApprovedPpmpItemAsync(
                    requisition,
                    request.PPMPItemId,
                    request.InventoryItemId,
                    lockedCancellationToken);

                EnsureAllocationAvailable(
                    ppmpItem,
                    request.QuantityRequested,
                    ppmpItem.EstimatedUnitCost);

                var item = new RequisitionItem(
                    requisition.Id,
                    request.PPMPItemId,
                    request.InventoryItemId,
                    request.QuantityRequested,
                    ppmpItem.EstimatedUnitCost,
                    request.Notes);

                requisition.AddItem(item);

                await _repository.AddItemAsync(item, lockedCancellationToken);
                await _repository.SaveChangesAsync(lockedCancellationToken);

                return MapToResponse(requisition);
            },
            cancellationToken);
    }

    public async Task<RequisitionResponse?> UpdateItemAsync(
        Guid requisitionId,
        Guid requisitionItemId,
        UpdateRequisitionItemRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.QuantityRequested <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(request.QuantityRequested),
                "Requested quantity must be greater than zero.");

        var requisition = await _repository.GetByIdAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        if (requisition.Status != RequisitionStatus.Draft)
            throw new InvalidOperationException(
                "Items can only be updated in draft requisitions.");

        var existingItem = requisition.Items.FirstOrDefault(
            item => item.Id == requisitionItemId);

        if (existingItem is null)
            throw new KeyNotFoundException(
                "The requisition item was not found.");

        return await _repository.ExecuteWithPpmpAllocationLocksAsync(
            [existingItem.PPMPItemId],
            async lockedCancellationToken =>
            {
                var trackedRequisition = await _repository.GetByIdAsync(
                    requisitionId,
                    lockedCancellationToken);

                if (trackedRequisition is null)
                    return null;

                if (trackedRequisition.Status != RequisitionStatus.Draft)
                    throw new InvalidOperationException(
                        "Items can only be updated in draft requisitions.");

                var item = trackedRequisition.Items.FirstOrDefault(
                    existing => existing.Id == requisitionItemId);

                if (item is null)
                    throw new KeyNotFoundException(
                        "The requisition item was not found.");

                var ppmpItem = await GetApprovedPpmpItemAsync(
                    trackedRequisition,
                    item.PPMPItemId,
                    item.InventoryItemId,
                    lockedCancellationToken);

                EnsureAllocationAvailable(
                    ppmpItem,
                    request.QuantityRequested,
                    ppmpItem.EstimatedUnitCost);

                item.ChangeAmounts(
                    request.QuantityRequested,
                    ppmpItem.EstimatedUnitCost);
                item.UpdateNotes(request.Notes);

                await _repository.SaveChangesAsync(lockedCancellationToken);

                return MapToResponse(trackedRequisition);
            },
            cancellationToken);
    }

    public async Task<RequisitionResponse?> RemoveItemAsync(
        Guid requisitionId,
        Guid requisitionItemId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await _repository.GetByIdAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        if (requisition.Status != RequisitionStatus.Draft)
            throw new InvalidOperationException(
                "Items can only be removed from draft requisitions.");

        requisition.RemoveItem(requisitionItemId);

        await _repository.SaveChangesAsync(cancellationToken);

        return MapToResponse(requisition);
    }

    public async Task<RequisitionResponse?> SubmitAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await _repository.GetByIdAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        if (requisition.Status != RequisitionStatus.Draft)
            throw new InvalidOperationException(
                "Only draft requisitions can be submitted.");

        var ppmpItemIds = requisition.Items
            .Select(item => item.PPMPItemId)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();

        return await _repository.ExecuteWithPpmpAllocationLocksAsync(
            ppmpItemIds,
            async lockedCancellationToken =>
            {
                var trackedRequisition = await _repository.GetByIdAsync(
                    requisitionId,
                    lockedCancellationToken);

                if (trackedRequisition is null)
                    return null;

                if (trackedRequisition.Status != RequisitionStatus.Draft)
                    throw new InvalidOperationException(
                        "Only draft requisitions can be submitted.");

                foreach (var item in trackedRequisition.Items)
                {
                    var ppmpItem = await GetApprovedPpmpItemAsync(
                        trackedRequisition,
                        item.PPMPItemId,
                        item.InventoryItemId,
                        lockedCancellationToken);

                    EnsureAllocationAvailable(
                        ppmpItem,
                        item.QuantityRequested,
                        item.EstimatedUnitCost);
                }

                trackedRequisition.Submit();

                await _repository.SaveChangesAsync(lockedCancellationToken);

                return MapToResponse(trackedRequisition);
            },
            cancellationToken);
    }

    public async Task<RequisitionResponse?> ApproveAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await _repository.GetByIdAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        requisition.Approve();

        await _repository.SaveChangesAsync(cancellationToken);

        return MapToResponse(requisition);
    }

    public async Task<RequisitionResponse?> RejectAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await _repository.GetByIdAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        requisition.Reject();

        await _repository.SaveChangesAsync(cancellationToken);

        return MapToResponse(requisition);
    }

    public async Task<RequisitionResponse?> CancelAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await _repository.GetByIdAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        requisition.Cancel();

        await _repository.SaveChangesAsync(cancellationToken);

        return MapToResponse(requisition);
    }

    public async Task<RequisitionResponse?> FulfillAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await _repository.GetByIdAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        if (requisition.Status != RequisitionStatus.Approved &&
            requisition.Status != RequisitionStatus.FulfillmentInProgress)
        {
            throw new InvalidOperationException(
                "Only approved requisitions or requisitions already in progress " +
                "can be fulfilled.");
        }

        if (requisition.Items.Count == 0)
            throw new InvalidOperationException(
                "A requisition must contain at least one item to be fulfilled.");

        var requestedItems = requisition.Items
            .GroupBy(item => item.InventoryItemId)
            .Select(group => new RequisitionStockIssueRequest(
                group.Key,
                group.Sum(item => item.QuantityRequested)))
            .ToArray();

        // Only validate stock and claim the requisition when starting.
        if (requisition.Status == RequisitionStatus.Approved)
        {
            foreach (var item in requestedItems)
            {
                var availableQuantity =
                    await _inventoryService.GetAvailableQuantityAsync(
                        item.InventoryItemId,
                        cancellationToken);

                if (availableQuantity is null)
                    throw new KeyNotFoundException(
                        $"Inventory item '{item.InventoryItemId}' was not found.");

                if (availableQuantity.Value < item.Quantity)
                    throw new InvalidOperationException(
                        $"Insufficient stock for inventory item '{item.InventoryItemId}'. " +
                        $"Requested: {item.Quantity}, Available: {availableQuantity.Value}.");
            }

            requisition.BeginFulfillment();

            // Save the claim before attempting stock issuance.
            await _repository.SaveChangesAsync(cancellationToken);
        }

        // The inventory service checks for existing stock-out transactions.
        // Matching transactions must not cause another stock deduction.
        await _inventoryService.IssueStockBatchAsync(
            requestedItems,
            requisition.RequisitionNumber,
            cancellationToken);

        // Stock issuance may already have committed, so do not restore Approved
        // if the final requisition save fails.
        requisition.MarkFulfilled();

        await _repository.SaveChangesAsync(cancellationToken);

        return MapToResponse(requisition);
    }

    public async Task<RequisitionResponse?> MarkFulfilledAfterDeliveryAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await _repository.GetByIdAsync(
            requisitionId,
            cancellationToken);

        if (requisition is null)
            return null;

        // Recovery is idempotent: already fulfilled means success.
        // Do not save or issue inventory again.
        if (requisition.Status == RequisitionStatus.Fulfilled)
            return MapToResponse(requisition);

        if (requisition.Status != RequisitionStatus.Approved &&
            requisition.Status != RequisitionStatus.FulfillmentInProgress)
        {
            throw new InvalidOperationException(
                "Only approved requisitions or requisitions already in progress " +
                "can be fulfilled after delivery.");
        }

        if (requisition.Items.Count == 0)
            throw new InvalidOperationException(
                "A requisition must contain at least one item to be fulfilled.");

        if (requisition.Status == RequisitionStatus.Approved)
            requisition.BeginFulfillment();

        requisition.MarkFulfilled();

        await _repository.SaveChangesAsync(cancellationToken);

        return MapToResponse(requisition);
    }

    private async Task<RequisitionPpmpItem> GetApprovedPpmpItemAsync(
        Requisition requisition,
        Guid ppmpItemId,
        Guid inventoryItemId,
        CancellationToken cancellationToken)
    {
        var ppmpItem = await _ppmpService.GetPpmpItemAsync(
            ppmpItemId,
            cancellationToken);

        if (ppmpItem is null)
            throw new KeyNotFoundException(
                $"PPMP item '{ppmpItemId}' was not found.");

        if (!string.Equals(
                ppmpItem.PPMPStatus,
                ApprovedPpmpStatus,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"PPMP item '{ppmpItemId}' is not part of an approved PPMP. " +
                $"Current PPMP status: '{ppmpItem.PPMPStatus}'.");
        }

        if (!ppmpItem.FiscalYearIsOpen)
            throw new InvalidOperationException(
                "The fiscal year is closed. Requisition activity is not allowed.");

        if (ppmpItem.FiscalYearId != requisition.FiscalYearId)
            throw new InvalidOperationException(
                "The PPMP item does not belong to the requisition's fiscal year.");

        if (ppmpItem.DepartmentId != requisition.DepartmentId)
            throw new InvalidOperationException(
                "The PPMP item does not belong to the requisition's department.");

        if (ppmpItem.InventoryItemId != inventoryItemId)
            throw new InvalidOperationException(
                "The PPMP item does not match the selected inventory item.");

        return ppmpItem;
    }

    private static void EnsureAllocationAvailable(
        RequisitionPpmpItem ppmpItem,
        decimal requestedQuantity,
        decimal unitCost)
    {
        var committedQuantity = decimal.Round(
            ppmpItem.ReservedQuantity + ppmpItem.FulfilledQuantity,
            4,
            MidpointRounding.AwayFromZero);

        var remainingQuantity = ppmpItem.ApprovedQuantity - committedQuantity;

        if (requestedQuantity > remainingQuantity)
            throw new InvalidOperationException(
                $"Insufficient PPMP allocation for inventory item " +
                $"'{ppmpItem.InventoryItemId}'. Requested: {requestedQuantity}, " +
                $"Remaining: {Math.Max(0m, remainingQuantity)}.");

        var committedBudget = decimal.Round(
            ppmpItem.ReservedBudget + ppmpItem.FulfilledBudget,
            4,
            MidpointRounding.AwayFromZero);

        var remainingBudget = ppmpItem.ApprovedBudget - committedBudget;
        var requestedBudget = decimal.Round(
            requestedQuantity * unitCost,
            4,
            MidpointRounding.AwayFromZero);

        if (requestedBudget > remainingBudget)
            throw new InvalidOperationException(
                $"Insufficient PPMP budget for inventory item " +
                $"'{ppmpItem.InventoryItemId}'. Requested: {requestedBudget:0.0000}, " +
                $"Remaining: {Math.Max(0m, remainingBudget):0.0000}.");
    }

    private static void ValidatePpmpItemRequest(
        Guid ppmpItemId,
        Guid inventoryItemId,
        decimal quantityRequested)
    {
        if (ppmpItemId == Guid.Empty)
            throw new ArgumentException(
                "A PPMP item is required for every requisition item.",
                nameof(ppmpItemId));

        if (inventoryItemId == Guid.Empty)
            throw new ArgumentException(
                "Inventory item is required.",
                nameof(inventoryItemId));

        if (quantityRequested <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(quantityRequested),
                "Requested quantity must be greater than zero.");
    }

    private static RequisitionResponse MapToResponse(
        Requisition requisition)
    {
        return new RequisitionResponse(
            requisition.Id,
            requisition.RequisitionNumber,
            requisition.RequestedByEmployeeId,
            requisition.DepartmentId,
            requisition.FiscalYearId,
            requisition.RequestedAtUtc,
            requisition.Purpose,
            requisition.Status.ToString(),
            requisition.Items
                .Select(item => new RequisitionItemResponse(
                    item.Id,
                    item.PPMPItemId,
                    item.InventoryItemId,
                    item.QuantityRequested,
                    item.FulfilledQuantity,
                    item.EstimatedUnitCost,
                    item.Notes))
                .ToArray());
    }
}
