using Approvals.Infrastructure.Persistence;
using Delivery.Domain.Enums;
using Delivery.Infrastructure.Persistence;
using Fulfillment.Domain.Enums;
using Fulfillment.Infrastructure.Persistence;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;
using Planning.Infrastructure.Persistence;
using Reporting.Application.DTOs.Analytics;
using Reporting.Application.Interfaces;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;

namespace Reporting.Infrastructure.Persistence.Repositories;

/// <summary>
/// Read-only descriptive analytics queries across module contexts. This
/// follows the same approved reporting exception as ReportingRepository: no
/// data is modified and every query uses AsNoTracking.
/// </summary>
public partial class AnalyticsRepository(
    InventoryDbContext inventory,
    RequisitionsDbContext requisitions,
    DeliveryDbContext deliveries,
    OrganizationDbContext organization,
    FulfillmentDbContext fulfillment,
    PlanningDbContext planning,
    ApprovalsDbContext approvals) : IAnalyticsRepository
{
    public async Task<(DateTime? FromUtc, DateTime? ToUtc)>
        GetActiveFiscalYearRangeAsync(CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var fiscalYear = await planning.FiscalYears
            .AsNoTracking()
            .Where(year =>
                year.IsActive &&
                year.StartDate <= today &&
                year.EndDate >= today)
            .OrderByDescending(year => year.StartDate)
            .Select(year => new { year.StartDate, year.EndDate })
            .FirstOrDefaultAsync(cancellationToken);

        if (fiscalYear is null)
            return (null, null);

        return (
            fiscalYear.StartDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            fiscalYear.EndDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
    }

    public async Task<Guid?> GetProcessingDepartmentIdAsync(
        CancellationToken cancellationToken = default)
    {
        return await organization.Departments
            .AsNoTracking()
            .Where(department => department.IsProcessingDepartment)
            .Select(department => (Guid?)department.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<AnalyticsSummaryResponse> GetSummaryAsync(
        AnalyticsQueryScope scope,
        bool includeInventory,
        bool includeRequisitions,
        bool includeFulfillment,
        CancellationToken cancellationToken = default)
    {
        decimal? stockIssued = null;
        decimal? stockReceived = null;
        int? lowStock = null;
        int? requisitionsSubmitted = null;
        decimal? fulfillmentRate = null;
        int? completedFulfillments = null;
        int? acceptedFulfillments = null;

        if (includeInventory)
        {
            var totals = await GetStockMovementTotalsAsync(
                scope,
                includeReturns: false,
                cancellationToken);

            stockIssued = totals.Issued;
            stockReceived = totals.Received;

            var stockByItem =
                from item in inventory.InventoryItems.AsNoTracking()
                join balance in inventory.InventoryStockBalances.AsNoTracking()
                    on item.Id equals balance.InventoryItemId into balances
                from balance in balances.DefaultIfEmpty()
                select new
                {
                    item.Id,
                    item.ReorderLevel,
                    QuantityOnHand = balance == null
                        ? 0m
                        : balance.QuantityOnHand
                };

            lowStock = await stockByItem.CountAsync(
                row => row.QuantityOnHand > 0 &&
                       row.QuantityOnHand <= row.ReorderLevel,
                cancellationToken);
        }

        if (includeRequisitions)
        {
            requisitionsSubmitted = await QueryRequisitions(scope)
                .CountAsync(
                    requisition =>
                        requisition.Status != RequisitionStatus.Draft,
                    cancellationToken);
        }

        if (includeFulfillment)
        {
            var records = await QueryFulfillmentRecords(scope)
                .Select(record => new
                {
                    record.Status,
                    record.AcceptedAtUtc
                })
                .ToListAsync(cancellationToken);

            var accepted = records
                .Where(record => record.AcceptedAtUtc >= scope.FromUtc &&
                                 record.AcceptedAtUtc <= scope.ToUtc)
                .ToList();

            acceptedFulfillments = accepted.Count;
            completedFulfillments = accepted.Count(
                record => record.Status == FulfillmentStatus.Completed);

            fulfillmentRate = acceptedFulfillments > 0
                ? decimal.Round(
                    completedFulfillments.Value * 100m /
                    acceptedFulfillments.Value,
                    2,
                    MidpointRounding.AwayFromZero)
                : null;
        }

        var insights = new List<AnalyticsInsightResponse>();

        if (lowStock.HasValue && lowStock.Value > 0)
        {
            insights.Add(new AnalyticsInsightResponse(
                "low-stock",
                $"{lowStock.Value} inventory item(s) are currently at or below their reorder level."));
        }

        if (stockIssued.HasValue && stockReceived.HasValue &&
            (stockIssued.Value > 0 || stockReceived.Value > 0))
        {
            insights.Add(new AnalyticsInsightResponse(
                "stock-activity",
                $"Stock received: {stockReceived.Value:0.##}; stock issued: {stockIssued.Value:0.##} during the selected period."));
        }

        if (requisitionsSubmitted.HasValue)
        {
            insights.Add(new AnalyticsInsightResponse(
                "requisitions",
                $"{requisitionsSubmitted.Value} requisition(s) were submitted during the selected period."));
        }

        if (fulfillmentRate.HasValue)
        {
            insights.Add(new AnalyticsInsightResponse(
                "fulfillment",
                $"Fulfillment completion rate is {fulfillmentRate.Value:0.##}% for accepted records in the selected period."));
        }

        return new AnalyticsSummaryResponse(
            scope.AccessScope,
            scope.FromUtc,
            scope.ToUtc,
            stockIssued,
            stockReceived,
            requisitionsSubmitted,
            lowStock,
            fulfillmentRate,
            completedFulfillments,
            acceptedFulfillments,
            insights);
    }

    private IQueryable<Requisitions.Domain.Entities.Requisition> QueryRequisitions(
        AnalyticsQueryScope scope)
    {
        var query = requisitions.Requisitions
            .AsNoTracking()
            .Where(requisition =>
                requisition.RequestedAtUtc >= scope.FromUtc &&
                requisition.RequestedAtUtc <= scope.ToUtc);

        if (scope.DepartmentId.HasValue)
        {
            var departmentId = scope.DepartmentId.Value;
            query = query.Where(requisition =>
                requisition.DepartmentId == departmentId);
        }

        if (scope.FiscalYearId.HasValue)
        {
            var fiscalYearId = scope.FiscalYearId.Value;
            query = query.Where(requisition =>
                requisition.FiscalYearId == fiscalYearId);
        }

        return query;
    }

    private IQueryable<Fulfillment.Domain.Entities.FulfillmentRecord>
        QueryFulfillmentRecords(AnalyticsQueryScope scope)
    {
        var query = fulfillment.FulfillmentRecords.AsNoTracking();

        var departmentId = scope.IsGlobal
            ? scope.DepartmentId
            : scope.IncludeAllForOperations
                ? null
                : scope.DepartmentId;

        if (departmentId.HasValue)
        {
            var filterDepartmentId = departmentId.Value;
            query = query.Where(record =>
                record.RequestingDepartmentId == filterDepartmentId);
        }

        return query;
    }

    private IQueryable<Requisitions.Domain.Entities.Requisition>
        QueryRequisitionLookup(AnalyticsQueryScope scope)
    {
        var query = requisitions.Requisitions.AsNoTracking();

        var departmentId = scope.IsGlobal
            ? scope.DepartmentId
            : scope.IncludeAllForOperations
                ? null
                : scope.DepartmentId;

        if (departmentId.HasValue)
        {
            var filterDepartmentId = departmentId.Value;
            query = query.Where(requisition =>
                requisition.DepartmentId == filterDepartmentId);
        }

        return query;
    }

    private async Task<HashSet<string>> GetInternalTransferReferencesAsync(
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken cancellationToken)
    {
        var candidateReferences = await inventory.InventoryStockTransactions
            .AsNoTracking()
            .Where(transaction =>
                transaction.CreatedAtUtc >= fromUtc &&
                transaction.CreatedAtUtc <= toUtc &&
                transaction.ReferenceNumber != null)
            .GroupBy(transaction => transaction.ReferenceNumber!)
            .Select(group => new
            {
                Reference = group.Key,
                HasStockIn = group.Any(item =>
                    item.TransactionType == InventoryStockTransactionType.StockIn),
                HasStockOut = group.Any(item =>
                    item.TransactionType == InventoryStockTransactionType.StockOut),
                HasMissingLocation = group.Any(item =>
                    item.StorageLocationId == null)
            })
            .Where(group =>
                group.HasStockIn &&
                group.HasStockOut &&
                !group.HasMissingLocation)
            .Select(group => group.Reference)
            .ToListAsync(cancellationToken);

        if (candidateReferences.Count == 0)
            return new HashSet<string>(StringComparer.Ordinal);

        var locationRows = await inventory.InventoryStockTransactions
            .AsNoTracking()
            .Where(transaction =>
                transaction.CreatedAtUtc >= fromUtc &&
                transaction.CreatedAtUtc <= toUtc &&
                transaction.ReferenceNumber != null &&
                candidateReferences.Contains(transaction.ReferenceNumber) &&
                transaction.StorageLocationId != null)
            .Select(transaction => new
            {
                Reference = transaction.ReferenceNumber!,
                LocationId = transaction.StorageLocationId!.Value
            })
            .Distinct()
            .ToListAsync(cancellationToken);

        return locationRows
            .GroupBy(row => row.Reference, StringComparer.Ordinal)
            .Where(group => group
                .Select(row => row.LocationId)
                .Distinct()
                .Count() == 2)
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);
    }

    private sealed record StockMovementTotals(
        decimal Received,
        decimal Issued,
        decimal Adjusted);

    private async Task<StockMovementTotals> GetStockMovementTotalsAsync(
        AnalyticsQueryScope scope,
        bool includeReturns,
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
                  transaction.CreatedAtUtc <= scope.ToUtc
            select new
            {
                Transaction = transaction,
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
            query = query.Where(row =>
                inventory.StorageLocations.Any(location =>
                    location.Id == row.Transaction.StorageLocationId &&
                    location.WarehouseId == warehouseId));
        }

        var grouped = await query
            .Where(row =>
                row.Transaction.ReferenceNumber == null ||
                (!transferReferences.Contains(row.Transaction.ReferenceNumber) &&
                 !row.Transaction.ReferenceNumber.StartsWith("OPENING-") &&
                 !row.Transaction.ReferenceNumber.StartsWith("SEED-OPENING-")))
            .GroupBy(row => row.Transaction.TransactionType)
            .Select(group => new
            {
                TransactionType = group.Key,
                TotalQuantity = group.Sum(item => item.Transaction.Quantity),
                TotalAdjustment = group.Sum(item =>
                    item.Transaction.QuantityAfter >=
                        item.Transaction.QuantityBefore
                        ? item.Transaction.QuantityAfter -
                          item.Transaction.QuantityBefore
                        : item.Transaction.QuantityBefore -
                          item.Transaction.QuantityAfter)
            })
            .ToListAsync(cancellationToken);

        decimal received = grouped
            .Where(group =>
                group.TransactionType == InventoryStockTransactionType.StockIn)
            .Sum(group => group.TotalQuantity);
        decimal issued = grouped
            .Where(group =>
                group.TransactionType == InventoryStockTransactionType.StockOut)
            .Sum(group => group.TotalQuantity);
        decimal adjusted = grouped
            .Where(group =>
                group.TransactionType == InventoryStockTransactionType.Adjustment)
            .Sum(group => group.TotalAdjustment);

        if (includeReturns)
        {
            var returnQuery =
                from returnItem in requisitions.RequisitionIssuanceReturnItems
                    .AsNoTracking()
                join returnDocument in requisitions.RequisitionIssuanceReturns
                    .AsNoTracking()
                    on returnItem.ReturnDocumentId equals returnDocument.Id
                where returnDocument.ReturnedAtUtc >= scope.FromUtc &&
                      returnDocument.ReturnedAtUtc <= scope.ToUtc
                select returnItem.QuantityReturned;

            var returned = await returnQuery
                .SumAsync(quantity => (decimal?)quantity, cancellationToken) ?? 0m;

            received += returned;
        }

        return new StockMovementTotals(received, issued, adjusted);
    }

    private static string FormatBucketLabel(DateTime periodStart, string grouping)
    {
        return grouping switch
        {
            "daily" => periodStart.ToString("MMM d"),
            "weekly" => periodStart.ToString("MMM d"),
            _ => periodStart.ToString("MMM yyyy")
        };
    }

    private static DateTime GetBucketStart(DateTime value, string grouping)
    {
        var date = value.Date;

        return grouping switch
        {
            "daily" => DateTime.SpecifyKind(date, DateTimeKind.Utc),
            "weekly" => DateTime.SpecifyKind(
                date.AddDays(-(int)date.DayOfWeek),
                DateTimeKind.Utc),
            _ => new DateTime(date.Year, date.Month, 1, 0, 0, 0, DateTimeKind.Utc)
        };
    }
}
