using Fulfillment.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Reporting.Application.DTOs.Analytics;

namespace Reporting.Infrastructure.Persistence.Repositories;

public partial class AnalyticsRepository
{
    public async Task<FulfillmentAnalyticsResponse> GetFulfillmentAsync(
        AnalyticsQueryScope scope,
        CancellationToken cancellationToken = default)
    {
        var records = await QueryFulfillmentRecords(scope)
            .Select(record => new
            {
                record.AcceptedAtUtc,
                record.CompletedAtUtc,
                record.Status
            })
            .ToListAsync(cancellationToken);

        var acceptedCohort = records
            .Where(record =>
                record.AcceptedAtUtc >= scope.FromUtc &&
                record.AcceptedAtUtc <= scope.ToUtc &&
                record.Status != FulfillmentStatus.Cancelled)
            .ToList();

        var acceptedRecords = acceptedCohort.Count;
        var completedCohort = acceptedCohort.Count(record =>
            record.Status == FulfillmentStatus.Completed);

        decimal? completionRate = acceptedRecords > 0
            ? decimal.Round(
                completedCohort * 100m / acceptedRecords,
                2,
                MidpointRounding.AwayFromZero)
            : null;

        var statusCounts = new Dictionary<string, int>
        {
            ["Pending"] = 0,
            ["Processing"] = 0,
            ["On hold"] = 0,
            ["Completed"] = 0
        };

        foreach (var record in acceptedCohort)
        {
            var bucket = record.Status switch
            {
                FulfillmentStatus.Accepted => "Pending",
                FulfillmentStatus.Completed => "Completed",
                FulfillmentStatus.OnHold => "On hold",
                FulfillmentStatus.Cancelled => null,
                _ => "Processing"
            };

            if (bucket is not null)
                statusCounts[bucket]++;
        }

        var completedInPeriod = records
            .Where(record =>
                record.Status == FulfillmentStatus.Completed &&
                record.CompletedAtUtc != null &&
                record.CompletedAtUtc.Value >= scope.FromUtc &&
                record.CompletedAtUtc.Value <= scope.ToUtc)
            .ToList();

        var durations = completedInPeriod
            .Select(record => Math.Max(
                0d,
                (record.CompletedAtUtc!.Value - record.AcceptedAtUtc).TotalHours))
            .ToList();

        double? averageProcessingHours = durations.Count > 0
            ? Math.Round(
                durations.Average(),
                2,
                MidpointRounding.AwayFromZero)
            : null;

        var completionBuckets = new Dictionary<DateTime, int>();

        foreach (var record in completedInPeriod)
        {
            var bucketStart = GetBucketStart(
                record.CompletedAtUtc!.Value,
                scope.Grouping);
            completionBuckets[bucketStart] =
                completionBuckets.GetValueOrDefault(bucketStart) + 1;
        }

        var completionTrend = completionBuckets
            .OrderBy(entry => entry.Key)
            .Select(entry => new AnalyticsSeriesPointResponse(
                entry.Key,
                FormatBucketLabel(entry.Key, scope.Grouping),
                entry.Value,
                0m))
            .ToList();

        var durationGroups = completedInPeriod
            .GroupBy(record => new DateTime(
                record.CompletedAtUtc!.Value.Year,
                record.CompletedAtUtc.Value.Month,
                1,
                0, 0, 0, DateTimeKind.Utc))
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                var hours = group
                    .Select(record => Math.Max(
                        0d,
                        (record.CompletedAtUtc!.Value - record.AcceptedAtUtc)
                            .TotalHours))
                    .ToList();

                return new AnalyticsDurationPointResponse(
                    group.Key,
                    group.Key.ToString("MMM yyyy"),
                    Math.Round(hours.Average(), 2, MidpointRounding.AwayFromZero),
                    hours.Count);
            })
            .ToList();

        return new FulfillmentAnalyticsResponse(
            scope.AccessScope,
            scope.FromUtc,
            scope.ToUtc,
            scope.Grouping,
            acceptedRecords,
            completedCohort,
            completionRate,
            averageProcessingHours,
            durations.Count,
            completionTrend,
            statusCounts
                .Select(entry => new AnalyticsStatusCountResponse(
                    entry.Key,
                    entry.Value))
                .ToList(),
            durationGroups);
    }

    public async Task<DeliveryAnalyticsResponse> GetDeliveryAsync(
        AnalyticsQueryScope scope,
        CancellationToken cancellationToken = default)
    {
        var departmentFilter = scope.IsGlobal
            ? scope.DepartmentId
            : scope.IncludeAllForOperations
                ? null
                : scope.DepartmentId;

        HashSet<Guid>? departmentRequisitionIds = null;

        if (departmentFilter.HasValue)
        {
            var departmentId = departmentFilter.Value;
            var ids = await requisitions.Requisitions
                .AsNoTracking()
                .Where(requisition => requisition.DepartmentId == departmentId)
                .Select(requisition => requisition.Id)
                .ToListAsync(cancellationToken);
            departmentRequisitionIds = ids.ToHashSet();
        }

        var dispatchedQuery = deliveries.Deliveries
            .AsNoTracking()
            .Where(delivery =>
                delivery.DispatchedAtUtc != null &&
                delivery.DispatchedAtUtc >= scope.FromUtc &&
                delivery.DispatchedAtUtc <= scope.ToUtc &&
                delivery.Status == Delivery.Domain.Enums.DeliveryStatus.Dispatched);

        var dispatched = await dispatchedQuery
            .Select(delivery => new
            {
                delivery.Id,
                delivery.RequisitionId,
                DispatchedAtUtc = delivery.DispatchedAtUtc!.Value
            })
            .ToListAsync(cancellationToken);

        if (departmentRequisitionIds is not null)
        {
            dispatched = dispatched
                .Where(row => departmentRequisitionIds.Contains(row.RequisitionId))
                .ToList();
        }

        var dispatchedIds = dispatched.Select(row => row.Id).ToList();

        var deliveryItems = dispatchedIds.Count == 0
            ? []
            : await deliveries.DeliveryItems
                .AsNoTracking()
                .Where(item => dispatchedIds.Contains(item.DeliveryId))
                .Select(item => new
                {
                    item.DeliveryId,
                    item.Id,
                    item.QuantityPrepared
                })
                .ToListAsync(cancellationToken);

        var receiptLines = dispatchedIds.Count == 0
            ? []
            : await (
                from receipt in fulfillment.Set<Fulfillment.Domain.Entities.DeliveryReceipt>().AsNoTracking()
                join line in fulfillment.Set<Fulfillment.Domain.Entities.DeliveryReceiptLine>().AsNoTracking()
                    on receipt.Id equals line.DeliveryReceiptId
                where dispatchedIds.Contains(receipt.DeliveryId)
                select new
                {
                    receipt.DeliveryId,
                    line.DeliveryItemId,
                    line.QuantityReceived
                })
                .ToListAsync(cancellationToken);

        var receivedByItem = receiptLines
            .GroupBy(line => line.DeliveryItemId)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(line => line.QuantityReceived));

        var itemsByDelivery = deliveryItems
            .GroupBy(item => item.DeliveryId)
            .ToDictionary(group => group.Key, group => group.ToList());

        var fullyReceived = 0;
        var partiallyReceived = 0;
        var outstanding = 0;

        foreach (var delivery in dispatched)
        {
            var items = itemsByDelivery.GetValueOrDefault(delivery.Id);

            if (items is null || items.Count == 0)
            {
                outstanding++;
                continue;
            }

            var totalReceived = items.Sum(item =>
                receivedByItem.GetValueOrDefault(item.Id, 0m));

            if (totalReceived <= 0m)
            {
                outstanding++;
            }
            else if (items.All(item =>
                receivedByItem.GetValueOrDefault(item.Id, 0m) >=
                item.QuantityPrepared))
            {
                fullyReceived++;
            }
            else
            {
                partiallyReceived++;
            }
        }

        // Delivery and receiving trend for the selected period.
        var trendBuckets = new Dictionary<DateTime, (int Dispatched, int Received)>();

        foreach (var delivery in dispatched)
        {
            var bucket = GetBucketStart(delivery.DispatchedAtUtc, scope.Grouping);
            trendBuckets.TryGetValue(bucket, out var current);
            current.Dispatched++;
            trendBuckets[bucket] = current;
        }

        var receiptsInPeriod = await fulfillment
            .Set<Fulfillment.Domain.Entities.DeliveryReceipt>()
            .AsNoTracking()
            .Where(receipt =>
                receipt.ReceivedAtUtc >= scope.FromUtc &&
                receipt.ReceivedAtUtc <= scope.ToUtc)
            .Select(receipt => new
            {
                receipt.DeliveryId,
                receipt.ReceivedAtUtc
            })
            .ToListAsync(cancellationToken);

        if (departmentRequisitionIds is not null && receiptsInPeriod.Count > 0)
        {
            var receiptDeliveryIds = receiptsInPeriod
                .Select(receipt => receipt.DeliveryId)
                .Distinct()
                .ToList();

            var deliveryRequisitionPairs = await deliveries.Deliveries
                .AsNoTracking()
                .Where(delivery => receiptDeliveryIds.Contains(delivery.Id))
                .Select(delivery => new
                {
                    delivery.Id,
                    delivery.RequisitionId
                })
                .ToListAsync(cancellationToken);

            var allowedDeliveryIds = deliveryRequisitionPairs
                .Where(row => departmentRequisitionIds.Contains(row.RequisitionId))
                .Select(row => row.Id)
                .ToHashSet();

            receiptsInPeriod = receiptsInPeriod
                .Where(receipt => allowedDeliveryIds.Contains(receipt.DeliveryId))
                .ToList();
        }

        var receivedBuckets = new HashSet<(DateTime Bucket, Guid DeliveryId)>();

        foreach (var receipt in receiptsInPeriod)
        {
            var bucket = GetBucketStart(receipt.ReceivedAtUtc, scope.Grouping);
            receivedBuckets.Add((bucket, receipt.DeliveryId));
        }

        var receivedCounts = receivedBuckets
            .GroupBy(entry => entry.Bucket)
            .ToDictionary(group => group.Key, group => group.Count());

        var allTrendKeys = trendBuckets.Keys
            .Concat(receivedCounts.Keys)
            .Distinct()
            .OrderBy(key => key);

        var trend = allTrendKeys
            .Select(key => new AnalyticsSeriesPointResponse(
                key,
                FormatBucketLabel(key, scope.Grouping),
                trendBuckets.GetValueOrDefault(key).Dispatched,
                receivedCounts.GetValueOrDefault(key)))
            .ToList();

        // Receiving exceptions for the period.
        var exceptionsQuery = fulfillment
            .Set<Fulfillment.Domain.Entities.DeliveryReceivingException>()
            .AsNoTracking()
            .Where(exception =>
                exception.RecordedAtUtc >= scope.FromUtc &&
                exception.RecordedAtUtc <= scope.ToUtc);

        var exceptions = await exceptionsQuery
            .Select(exception => new
            {
                exception.RequisitionId,
                exception.Status
            })
            .ToListAsync(cancellationToken);

        if (departmentRequisitionIds is not null)
        {
            exceptions = exceptions
                .Where(exception =>
                    departmentRequisitionIds.Contains(exception.RequisitionId))
                .ToList();
        }

        var openExceptions = exceptions.Count(exception =>
            exception.Status == Fulfillment.Domain.Entities.ReceivingExceptionStatus.Open);
        var underReviewExceptions = exceptions.Count(exception =>
            exception.Status == Fulfillment.Domain.Entities.ReceivingExceptionStatus.UnderReview);
        var resolvedExceptions = exceptions.Count(exception =>
            exception.Status == Fulfillment.Domain.Entities.ReceivingExceptionStatus.Resolved);

        return new DeliveryAnalyticsResponse(
            scope.AccessScope,
            scope.FromUtc,
            scope.ToUtc,
            scope.Grouping,
            dispatched.Count,
            fullyReceived,
            partiallyReceived,
            outstanding,
            exceptions.Count,
            openExceptions,
            underReviewExceptions,
            resolvedExceptions,
            trend,
            [
                new AnalyticsStatusCountResponse("Open", openExceptions),
                new AnalyticsStatusCountResponse("Under review", underReviewExceptions),
                new AnalyticsStatusCountResponse("Resolved", resolvedExceptions)
            ]);
    }
}
