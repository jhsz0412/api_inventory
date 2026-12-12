using Delivery.Application.Interfaces;
using Delivery.Domain.Enums;
using Inventory.Application.DTOs;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Requisitions.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Adapts the existing Inventory application service to the warehouse issuance
/// contract. Requisitions never touch the Inventory DbContext directly and all
/// deductions go through <see cref="IInventoryService.IssueStockAtLocationBatchAsync"/>.
/// </summary>
public sealed class RequisitionIssuanceInventoryService
    : IRequisitionIssuanceInventoryService
{
    private readonly IInventoryService _inventoryService;
    private readonly IDeliveryRepository _deliveryRepository;

    public RequisitionIssuanceInventoryService(
        IInventoryService inventoryService,
        IDeliveryRepository deliveryRepository)
    {
        _inventoryService = inventoryService;
        _deliveryRepository = deliveryRepository;
    }

    public async Task ValidateAsync(
        RequisitionIssuanceStockContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Items is null || context.Items.Count == 0)
            throw new ArgumentException(
                "At least one stock issue item is required.",
                nameof(context));

        // A dispatched delivery has already deducted the requisition stock from
        // Inventory. Issuing it again through a warehouse document would
        // deduct the same stock twice.
        await EnsureDeliveryHasNotBeenDispatchedAsync(
            context.RequisitionId,
            context.RequisitionNumber,
            cancellationToken);

        foreach (var itemGroup in context.Items.GroupBy(
                     item => item.InventoryItemId))
        {
            var inventoryItem = await _inventoryService.GetItemByIdAsync(
                itemGroup.Key,
                cancellationToken)
                ?? throw new KeyNotFoundException(
                    $"Inventory item '{itemGroup.Key}' was not found.");

            if (!inventoryItem.IsActive)
            {
                throw new InvalidOperationException(
                    $"Inventory item '{inventoryItem.ItemCode}' is inactive " +
                    "and cannot be issued.");
            }

            await EnsureLegacyFulfillmentHasNotRunAsync(
                inventoryItem.Id,
                context.RequisitionNumber,
                cancellationToken);

            var aggregateBalance =
                await _inventoryService.GetStockBalanceAsync(
                    inventoryItem.Id,
                    cancellationToken);

            var aggregateQuantity =
                aggregateBalance?.QuantityOnHand ?? 0m;

            var locationBalances =
                await _inventoryService.GetLocationStockBalancesByItemIdAsync(
                    inventoryItem.Id,
                    cancellationToken);

            var locationTotal = locationBalances.Sum(
                balance => balance.QuantityOnHand);

            if (aggregateQuantity != locationTotal)
            {
                throw new InvalidOperationException(
                    $"Inventory item '{inventoryItem.StockNumber}' " +
                    $"({inventoryItem.Name}) has inconsistent stock balances. " +
                    $"Aggregate quantity is {aggregateQuantity}, but the storage " +
                    $"locations total {locationTotal}. Correct the balances " +
                    "before issuing stock.");
            }

            var requestedTotal = itemGroup.Sum(item => item.Quantity);

            if (requestedTotal > aggregateQuantity)
            {
                throw new InvalidOperationException(
                    $"Insufficient stock for inventory item " +
                    $"'{inventoryItem.StockNumber}' ({inventoryItem.Name}). " +
                    $"Requested: {requestedTotal}, Available: " +
                    $"{aggregateQuantity}.");
            }

            foreach (var item in itemGroup)
            {
                var location =
                    await _inventoryService.GetStorageLocationByIdAsync(
                        item.StorageLocationId,
                        cancellationToken)
                    ?? throw new KeyNotFoundException(
                        $"Storage location '{item.StorageLocationId}' was " +
                        "not found.");

                if (!location.IsActive)
                {
                    throw new InvalidOperationException(
                        $"Storage location '{location.Code}' is inactive and " +
                        "cannot be used for issuance.");
                }

                var locationBalance =
                    await _inventoryService.GetLocationStockBalanceAsync(
                        inventoryItem.Id,
                        location.Id,
                        cancellationToken);

                if (locationBalance is null ||
                    locationBalance.QuantityOnHand < item.Quantity)
                {
                    throw new InvalidOperationException(
                        $"Insufficient stock for inventory item " +
                        $"'{inventoryItem.StockNumber}' at storage location " +
                        $"'{location.Code}'. Requested: {item.Quantity}, " +
                        $"Available: {locationBalance?.QuantityOnHand ?? 0m}.");
                }
            }
        }
    }

    public Task IssueAsync(
        RequisitionIssuanceStockContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var request = new IssueStockAtLocationBatchRequest(
            context.IssuanceNumber,
            context.Items
                .Select(item => new IssueStockAtLocationBatchItemRequest(
                    item.InventoryItemId,
                    item.StorageLocationId,
                    item.Quantity))
                .ToArray(),
            context.Remarks);

        return _inventoryService.IssueStockAtLocationBatchAsync(
            request,
            cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, RequisitionIssuanceInventoryItemInfo>>
        GetItemsAsync(
            IReadOnlyCollection<Guid> inventoryItemIds,
            CancellationToken cancellationToken = default)
    {
        if (inventoryItemIds.Count == 0)
            return new Dictionary<Guid, RequisitionIssuanceInventoryItemInfo>();

        var items = await _inventoryService.GetItemsByIdsAsync(
            inventoryItemIds,
            cancellationToken);

        var units = await _inventoryService.GetUnitsOfMeasureAsync(
            cancellationToken);

        var unitsById = units.ToDictionary(unit => unit.Id);

        return items.ToDictionary(
            item => item.Id,
            item => new RequisitionIssuanceInventoryItemInfo(
                item.Id,
                item.StockNumber,
                item.Name,
                unitsById.GetValueOrDefault(item.UnitOfMeasureId)?.Name
                    ?? string.Empty,
                item.IsActive));
    }

    public async Task<IReadOnlyDictionary<Guid, RequisitionIssuanceStorageLocationInfo>>
        GetStorageLocationsAsync(
            IReadOnlyCollection<Guid> storageLocationIds,
            CancellationToken cancellationToken = default)
    {
        var result =
            new Dictionary<Guid, RequisitionIssuanceStorageLocationInfo>();

        foreach (var storageLocationId in storageLocationIds.Distinct())
        {
            var location = await _inventoryService.GetStorageLocationByIdAsync(
                storageLocationId,
                cancellationToken);

            if (location is null)
                continue;

            var warehouse = await _inventoryService.GetWarehouseByIdAsync(
                location.WarehouseId,
                cancellationToken);

            result[location.Id] =
                new RequisitionIssuanceStorageLocationInfo(
                    location.Id,
                    location.Code,
                    location.Name,
                    warehouse?.Code ?? string.Empty,
                    warehouse?.Name ?? string.Empty,
                    location.IsActive);
        }

        return result;
    }

    private async Task EnsureDeliveryHasNotBeenDispatchedAsync(
        Guid requisitionId,
        string requisitionNumber,
        CancellationToken cancellationToken)
    {
        var deliveries = await _deliveryRepository.GetByRequisitionIdAsync(
            requisitionId,
            cancellationToken);

        var dispatchedDelivery = deliveries.FirstOrDefault(
            delivery => delivery.Status == DeliveryStatus.Dispatched);

        if (dispatchedDelivery is not null)
        {
            throw new InvalidOperationException(
                $"Requisition '{requisitionNumber}' already has dispatched " +
                $"delivery '{dispatchedDelivery.DeliveryNumber}'. The delivery " +
                "path has already deducted the requisition stock, so a " +
                "warehouse issuance would deduct stock twice.");
        }
    }

    private async Task EnsureLegacyFulfillmentHasNotRunAsync(
        Guid inventoryItemId,
        string requisitionNumber,
        CancellationToken cancellationToken)
    {
        var transactions = await _inventoryService.GetStockTransactionsAsync(
            inventoryItemId,
            cancellationToken);

        var alreadyIssued = transactions.Any(transaction =>
            transaction.TransactionType ==
                InventoryStockTransactionType.StockOut &&
            string.Equals(
                transaction.ReferenceNumber,
                requisitionNumber,
                StringComparison.OrdinalIgnoreCase));

        if (alreadyIssued)
        {
            throw new InvalidOperationException(
                $"Requisition '{requisitionNumber}' has already deducted this " +
                "inventory item through the direct requisition fulfillment " +
                "path. A warehouse issuance would deduct stock twice.");
        }
    }
}
