using Inventory.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Reporting.Application.DTOs.Analytics;

namespace Reporting.Infrastructure.Persistence.Repositories;

public partial class AnalyticsRepository
{
    public async Task<InventoryAnalyticsResponse> GetInventoryAsync(
        AnalyticsQueryScope scope,
        CancellationToken cancellationToken = default)
    {
        var itemsQuery = inventory.InventoryItems.AsNoTracking();

        if (scope.CategoryId.HasValue)
        {
            var categoryId = scope.CategoryId.Value;
            itemsQuery = itemsQuery.Where(item => item.CategoryId == categoryId);
        }

        var items = await itemsQuery
            .Select(item => new { item.Id, item.ReorderLevel })
            .ToListAsync(cancellationToken);

        Dictionary<Guid, decimal> quantityByItem;

        if (scope.WarehouseId.HasValue)
        {
            var warehouseId = scope.WarehouseId.Value;

            var locationRows = await (
                from balance in inventory.InventoryLocationStockBalances.AsNoTracking()
                join location in inventory.StorageLocations.AsNoTracking()
                    on balance.StorageLocationId equals location.Id
                where location.WarehouseId == warehouseId
                select new { balance.InventoryItemId, balance.QuantityOnHand }
            ).ToListAsync(cancellationToken);

            quantityByItem = locationRows
                .GroupBy(row => row.InventoryItemId)
                .ToDictionary(
                    group => group.Key,
                    group => group.Sum(row => row.QuantityOnHand));
        }
        else
        {
            var balances = await inventory.InventoryStockBalances
                .AsNoTracking()
                .Select(balance => new
                {
                    balance.InventoryItemId,
                    balance.QuantityOnHand
                })
                .ToListAsync(cancellationToken);

            quantityByItem = balances.ToDictionary(
                balance => balance.InventoryItemId,
                balance => balance.QuantityOnHand);
        }

        var itemIds = items.Select(item => item.Id).ToHashSet();

        var lowStock = 0;
        var outOfStock = 0;
        var healthy = 0;
        decimal totalAvailable = 0m;

        foreach (var item in items)
        {
            var quantity = quantityByItem.GetValueOrDefault(item.Id, 0m);
            totalAvailable += quantity;

            if (quantity <= 0m)
                outOfStock++;
            else if (quantity <= item.ReorderLevel)
                lowStock++;
            else
                healthy++;
        }

        var movementTotals = await GetStockMovementTotalsAsync(
            scope,
            includeReturns: false,
            cancellationToken);

        var stockReturned = await requisitions.RequisitionIssuanceReturns
            .AsNoTracking()
            .Where(returnDocument =>
                returnDocument.ReturnedAtUtc >= scope.FromUtc &&
                returnDocument.ReturnedAtUtc <= scope.ToUtc)
            .Join(
                requisitions.RequisitionIssuanceReturnItems.AsNoTracking(),
                returnDocument => returnDocument.Id,
                item => item.ReturnDocumentId,
                (_, item) => item.QuantityReturned)
            .SumAsync(quantity => (decimal?)quantity, cancellationToken) ?? 0m;

        var categories = await (
            from item in itemsQuery
            join category in inventory.InventoryCategories.AsNoTracking()
                on item.CategoryId equals category.Id
            group item by new { category.Id, category.Name }
                into grouped
            select new AnalyticsCategoryDistributionResponse(
                grouped.Key.Id,
                grouped.Key.Name,
                grouped.Count())
        ).ToListAsync(cancellationToken);

        var movementTrend = await GetMovementTrendAsync(
            scope,
            cancellationToken);

        var topIssuedItems = await GetTopIssuedItemsAsync(
            scope,
            cancellationToken);

        var warehouseDistribution = await GetWarehouseDistributionAsync(
            scope,
            cancellationToken);

        var quantityByUnit = await GetQuantityByUnitAsync(
            scope,
            cancellationToken);

        return new InventoryAnalyticsResponse(
            scope.AccessScope,
            scope.FromUtc,
            scope.ToUtc,
            scope.Grouping,
            items.Count,
            totalAvailable,
            lowStock,
            outOfStock,
            movementTotals.Received,
            movementTotals.Issued,
            movementTotals.Adjusted,
            stockReturned,
            null,
            movementTrend,
            categories
                .OrderByDescending(category => category.ItemCount)
                .ThenBy(category => category.CategoryName)
                .ToList(),
            topIssuedItems,
            [
                new AnalyticsStatusCountResponse("Healthy stock", healthy),
                new AnalyticsStatusCountResponse("Low stock", lowStock),
                new AnalyticsStatusCountResponse("Out of stock", outOfStock)
            ],
            warehouseDistribution,
            quantityByUnit);
    }

    private async Task<IReadOnlyCollection<AnalyticsSeriesPointResponse>>
        GetMovementTrendAsync(
            AnalyticsQueryScope scope,
            CancellationToken cancellationToken)
    {
        var transferReferences = await GetInternalTransferReferencesAsync(
            scope.FromUtc,
            scope.ToUtc,
            cancellationToken);

        var query =
            from transaction in inventory.InventoryStockTransactions.AsNoTracking()
            join item in inventory.InventoryItems.AsNoTracking()
                on transaction.InventoryItemId equals item.Id
            where transaction.CreatedAtUtc >= scope.FromUtc &&
                  transaction.CreatedAtUtc <= scope.ToUtc &&
                  (transaction.TransactionType == InventoryStockTransactionType.StockIn ||
                   transaction.TransactionType == InventoryStockTransactionType.StockOut) &&
                  (transaction.ReferenceNumber == null ||
                   (!transferReferences.Contains(transaction.ReferenceNumber) &&
                    !transaction.ReferenceNumber.StartsWith("OPENING-") &&
                    !transaction.ReferenceNumber.StartsWith("SEED-OPENING-")))
            select new
            {
                transaction.CreatedAtUtc,
                transaction.TransactionType,
                transaction.Quantity,
                item.CategoryId,
                transaction.StorageLocationId
            };

        if (scope.CategoryId.HasValue)
        {
            var categoryId = scope.CategoryId.Value;
            query = query.Where(row => row.CategoryId == categoryId);
        }

        if (scope.WarehouseId.HasValue)
        {
            var warehouseId = scope.WarehouseId.Value;
            var locationIds = await inventory.StorageLocations
                .AsNoTracking()
                .Where(location => location.WarehouseId == warehouseId)
                .Select(location => location.Id)
                .ToListAsync(cancellationToken);

            query = query.Where(row =>
                row.StorageLocationId != null &&
                locationIds.Contains(row.StorageLocationId.Value));
        }

        var daily = await query
            .GroupBy(row => new
            {
                row.CreatedAtUtc.Year,
                row.CreatedAtUtc.Month,
                row.CreatedAtUtc.Day,
                row.TransactionType
            })
            .Select(group => new
            {
                group.Key.Year,
                group.Key.Month,
                group.Key.Day,
                group.Key.TransactionType,
                Quantity = group.Sum(item => item.Quantity)
            })
            .ToListAsync(cancellationToken);

        var buckets = new Dictionary<DateTime, (decimal In, decimal Out)>();

        foreach (var row in daily)
        {
            var date = new DateTime(
                row.Year, row.Month, row.Day, 0, 0, 0, DateTimeKind.Utc);
            var bucketStart = GetBucketStart(date, scope.Grouping);

            buckets.TryGetValue(bucketStart, out var current);
            if (row.TransactionType == InventoryStockTransactionType.StockIn)
                current.In += row.Quantity;
            else
                current.Out += row.Quantity;

            buckets[bucketStart] = current;
        }

        return buckets
            .OrderBy(entry => entry.Key)
            .Select(entry => new AnalyticsSeriesPointResponse(
                entry.Key,
                FormatBucketLabel(entry.Key, scope.Grouping),
                entry.Value.In,
                entry.Value.Out))
            .ToList();
    }

    private async Task<IReadOnlyCollection<InventoryTopIssuedItemResponse>>
        GetTopIssuedItemsAsync(
            AnalyticsQueryScope scope,
            CancellationToken cancellationToken)
    {
        var transferReferences = await GetInternalTransferReferencesAsync(
            scope.FromUtc,
            scope.ToUtc,
            cancellationToken);

        var query =
            from transaction in inventory.InventoryStockTransactions.AsNoTracking()
            join item in inventory.InventoryItems.AsNoTracking()
                on transaction.InventoryItemId equals item.Id
            where transaction.CreatedAtUtc >= scope.FromUtc &&
                  transaction.CreatedAtUtc <= scope.ToUtc &&
                  transaction.TransactionType == InventoryStockTransactionType.StockOut &&
                  (transaction.ReferenceNumber == null ||
                   !transferReferences.Contains(transaction.ReferenceNumber))
            select new
            {
                transaction.InventoryItemId,
                transaction.Quantity,
                item.CategoryId
            };

        if (scope.CategoryId.HasValue)
        {
            var categoryId = scope.CategoryId.Value;
            query = query.Where(row => row.CategoryId == categoryId);
        }

        if (scope.WarehouseId.HasValue)
        {
            var warehouseId = scope.WarehouseId.Value;

            // Warehouse filtering is applied by recomputing issued totals from
            // transactions at that warehouse's storage locations.
            var warehouseRows = await (
                from transaction in inventory.InventoryStockTransactions.AsNoTracking()
                join location in inventory.StorageLocations.AsNoTracking()
                    on transaction.StorageLocationId equals location.Id
                where transaction.CreatedAtUtc >= scope.FromUtc &&
                      transaction.CreatedAtUtc <= scope.ToUtc &&
                      transaction.TransactionType == InventoryStockTransactionType.StockOut &&
                      location.WarehouseId == warehouseId &&
                      (transaction.ReferenceNumber == null ||
                       !transferReferences.Contains(transaction.ReferenceNumber))
                group transaction by transaction.InventoryItemId into grouped
                select new
                {
                    ItemId = grouped.Key,
                    Quantity = grouped.Sum(item => item.Quantity)
                })
                .OrderByDescending(row => row.Quantity)
                .Take(10)
                .ToListAsync(cancellationToken);

            return await MapTopIssuedItemsAsync(
                warehouseRows
                    .Select(row => (row.ItemId, row.Quantity))
                    .ToList(),
                cancellationToken);
        }

        var rows = await query
            .GroupBy(row => row.InventoryItemId)
            .Select(grouped => new
            {
                ItemId = grouped.Key,
                Quantity = grouped.Sum(item => item.Quantity)
            })
            .OrderByDescending(row => row.Quantity)
            .Take(10)
            .ToListAsync(cancellationToken);

        return await MapTopIssuedItemsAsync(
            rows.Select(row => (row.ItemId, row.Quantity)).ToList(),
            cancellationToken);
    }

    private async Task<IReadOnlyCollection<InventoryTopIssuedItemResponse>>
        MapTopIssuedItemsAsync(
            IReadOnlyCollection<(Guid ItemId, decimal Quantity)> rows,
            CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
            return [];

        var itemIds = rows.Select(row => row.ItemId).ToList();

        var itemDetails = await (
            from item in inventory.InventoryItems.AsNoTracking()
            join unit in inventory.UnitsOfMeasure.AsNoTracking()
                on item.UnitOfMeasureId equals unit.Id into units
            from unit in units.DefaultIfEmpty()
            where itemIds.Contains(item.Id)
            select new
            {
                item.Id,
                item.ItemCode,
                item.StockNumber,
                item.Name,
                UnitName = unit == null ? string.Empty : unit.Name
            })
            .ToListAsync(cancellationToken);

        var detailsById = itemDetails.ToDictionary(item => item.Id);

        return rows
            .Select(row =>
            {
                var details = detailsById.GetValueOrDefault(row.ItemId);

                return new InventoryTopIssuedItemResponse(
                    row.ItemId,
                    details?.ItemCode ?? string.Empty,
                    details?.StockNumber ?? string.Empty,
                    details?.Name ?? "Unknown item",
                    details?.UnitName ?? string.Empty,
                    row.Quantity);
            })
            .ToList();
    }

    private async Task<IReadOnlyCollection<AnalyticsWarehouseStockResponse>>
        GetWarehouseDistributionAsync(
            AnalyticsQueryScope scope,
            CancellationToken cancellationToken)
    {
        var query =
            from balance in inventory.InventoryLocationStockBalances.AsNoTracking()
            join item in inventory.InventoryItems.AsNoTracking()
                on balance.InventoryItemId equals item.Id
            join location in inventory.StorageLocations.AsNoTracking()
                on balance.StorageLocationId equals location.Id
            join warehouse in inventory.Warehouses.AsNoTracking()
                on location.WarehouseId equals warehouse.Id
            select new
            {
                warehouse.Id,
                warehouse.Code,
                warehouse.Name,
                balance.QuantityOnHand,
                item.CategoryId
            };

        if (scope.CategoryId.HasValue)
        {
            var categoryId = scope.CategoryId.Value;
            query = query.Where(row => row.CategoryId == categoryId);
        }

        if (scope.WarehouseId.HasValue)
        {
            var warehouseId = scope.WarehouseId.Value;
            query = query.Where(row => row.Id == warehouseId);
        }

        var groupedRows = await query
            .GroupBy(row => new { row.Id, row.Code, row.Name })
            .Select(grouped => new
            {
                grouped.Key.Id,
                grouped.Key.Code,
                grouped.Key.Name,
                QuantityOnHand = grouped.Sum(row => row.QuantityOnHand)
            })
            .ToListAsync(cancellationToken);

        return groupedRows
            .Select(row => new AnalyticsWarehouseStockResponse(
                row.Id,
                row.Code,
                row.Name,
                row.QuantityOnHand))
            .OrderByDescending(row => row.QuantityOnHand)
            .ToList();
    }

    private async Task<IReadOnlyCollection<AnalyticsUnitQuantityResponse>>
        GetQuantityByUnitAsync(
            AnalyticsQueryScope scope,
            CancellationToken cancellationToken)
    {
        var transferReferences = await GetInternalTransferReferencesAsync(
            scope.FromUtc,
            scope.ToUtc,
            cancellationToken);

        var query =
            from transaction in inventory.InventoryStockTransactions.AsNoTracking()
            join item in inventory.InventoryItems.AsNoTracking()
                on transaction.InventoryItemId equals item.Id
            join unit in inventory.UnitsOfMeasure.AsNoTracking()
                on item.UnitOfMeasureId equals unit.Id into units
            from unit in units.DefaultIfEmpty()
            where transaction.CreatedAtUtc >= scope.FromUtc &&
                  transaction.CreatedAtUtc <= scope.ToUtc &&
                  (transaction.TransactionType == InventoryStockTransactionType.StockIn ||
                   transaction.TransactionType == InventoryStockTransactionType.StockOut) &&
                  (transaction.ReferenceNumber == null ||
                   (!transferReferences.Contains(transaction.ReferenceNumber) &&
                    !transaction.ReferenceNumber.StartsWith("OPENING-") &&
                    !transaction.ReferenceNumber.StartsWith("SEED-OPENING-")))
            select new
            {
                UnitName = unit == null ? "Unspecified" : unit.Name,
                transaction.TransactionType,
                transaction.Quantity,
                item.CategoryId,
                transaction.StorageLocationId
            };

        if (scope.CategoryId.HasValue)
        {
            var categoryId = scope.CategoryId.Value;
            query = query.Where(row => row.CategoryId == categoryId);
        }

        if (scope.WarehouseId.HasValue)
        {
            var warehouseId = scope.WarehouseId.Value;
            var locationIds = await inventory.StorageLocations
                .AsNoTracking()
                .Where(location => location.WarehouseId == warehouseId)
                .Select(location => location.Id)
                .ToListAsync(cancellationToken);

            query = query.Where(row =>
                row.StorageLocationId != null &&
                locationIds.Contains(row.StorageLocationId.Value));
        }

        var rows = await query
            .GroupBy(row => new { row.UnitName, row.TransactionType })
            .Select(grouped => new
            {
                grouped.Key.UnitName,
                grouped.Key.TransactionType,
                Quantity = grouped.Sum(row => row.Quantity)
            })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(row => row.UnitName)
            .Select(group =>
            {
                var received = group
                    .Where(row =>
                        row.TransactionType == InventoryStockTransactionType.StockIn)
                    .Sum(row => row.Quantity);
                var issued = group
                    .Where(row =>
                        row.TransactionType == InventoryStockTransactionType.StockOut)
                    .Sum(row => row.Quantity);

                return new AnalyticsUnitQuantityResponse(
                    group.Key,
                    received,
                    issued);
            })
            .OrderBy(row => row.UnitOfMeasure)
            .ToList();
    }
}
