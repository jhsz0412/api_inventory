using Microsoft.EntityFrameworkCore;
using Reporting.Application.DTOs.Analytics;
using Requisitions.Domain.Enums;

namespace Reporting.Infrastructure.Persistence.Repositories;

public partial class AnalyticsRepository
{
    public async Task<RequisitionAnalyticsResponse> GetRequisitionsAsync(
        AnalyticsQueryScope scope,
        CancellationToken cancellationToken = default)
    {
        var rows = await QueryRequisitions(scope)
            .Select(requisition => new
            {
                requisition.Id,
                requisition.DepartmentId,
                requisition.Status,
                requisition.RequestedAtUtc
            })
            .ToListAsync(cancellationToken);

        var submittedRows = rows
            .Where(row => row.Status != RequisitionStatus.Draft)
            .ToList();

        var approved = submittedRows.Count(row =>
            row.Status is RequisitionStatus.Approved
                or RequisitionStatus.FulfillmentInProgress
                or RequisitionStatus.Fulfilled);
        var rejected = submittedRows.Count(row =>
            row.Status == RequisitionStatus.Rejected);
        var pending = submittedRows.Count(row =>
            row.Status == RequisitionStatus.Submitted);
        var cancelled = submittedRows.Count(row =>
            row.Status == RequisitionStatus.Cancelled);

        var decided = approved + rejected;
        decimal? approvalRate = decided > 0
            ? decimal.Round(
                approved * 100m / decided,
                2,
                MidpointRounding.AwayFromZero)
            : null;

        var submittedIds = submittedRows
            .Select(row => row.Id)
            .ToList();

        var approvalRows = submittedIds.Count == 0
            ? []
            : await approvals.RequisitionApprovals
                .AsNoTracking()
                .Where(approval =>
                    submittedIds.Contains(approval.RequisitionId) &&
                    approval.IsCompleted &&
                    approval.CompletedAtUtc != null &&
                    !approval.IsRejected &&
                    !approval.IsCancelled)
                .Select(approval => new
                {
                    approval.StartedAtUtc,
                    CompletedAtUtc = approval.CompletedAtUtc!.Value
                })
                .ToListAsync(cancellationToken);

        double? averageApprovalHours = null;

        if (approvalRows.Count > 0)
        {
            averageApprovalHours = Math.Round(
                approvalRows.Average(row =>
                    Math.Max(0d, (row.CompletedAtUtc - row.StartedAtUtc).TotalHours)),
                2,
                MidpointRounding.AwayFromZero);
        }

        var buckets = new Dictionary<DateTime, int>();

        foreach (var row in submittedRows)
        {
            var bucketStart = GetBucketStart(row.RequestedAtUtc, scope.Grouping);
            buckets[bucketStart] = buckets.GetValueOrDefault(bucketStart) + 1;
        }

        var volumeTrend = buckets
            .OrderBy(entry => entry.Key)
            .Select(entry => new AnalyticsSeriesPointResponse(
                entry.Key,
                FormatBucketLabel(entry.Key, scope.Grouping),
                entry.Value,
                0m))
            .ToList();

        var statusDistribution = rows
            .GroupBy(row => row.Status.ToString())
            .Select(group => new AnalyticsStatusCountResponse(
                group.Key,
                group.Count()))
            .OrderByDescending(row => row.Count)
            .ToList();

        var departmentComparisonAvailable = scope.IsGlobal;
        var departmentComparison =
            new List<AnalyticsDepartmentCountResponse>();

        if (departmentComparisonAvailable && submittedRows.Count > 0)
        {
            var groupedDepartments = submittedRows
                .GroupBy(row => row.DepartmentId)
                .Select(group => new
                {
                    DepartmentId = group.Key,
                    Count = group.Count()
                })
                .OrderByDescending(row => row.Count)
                .Take(10)
                .ToList();

            var departmentIds = groupedDepartments
                .Select(row => row.DepartmentId)
                .ToList();

            var departments = await organization.Departments
                .AsNoTracking()
                .Where(department => departmentIds.Contains(department.Id))
                .Select(department => new
                {
                    department.Id,
                    department.Code,
                    department.Name
                })
                .ToListAsync(cancellationToken);

            var departmentById = departments.ToDictionary(
                department => department.Id);

            foreach (var row in groupedDepartments)
            {
                var department = departmentById.GetValueOrDefault(row.DepartmentId);

                departmentComparison.Add(new AnalyticsDepartmentCountResponse(
                    row.DepartmentId,
                    department?.Code ?? string.Empty,
                    department?.Name ?? "Unknown department",
                    row.Count));
            }
        }

        var topRequestedItems = await GetTopRequestedItemsAsync(
            submittedIds,
            cancellationToken);

        return new RequisitionAnalyticsResponse(
            scope.AccessScope,
            scope.FromUtc,
            scope.ToUtc,
            scope.Grouping,
            submittedRows.Count,
            approved,
            rejected,
            pending,
            cancelled,
            approvalRate,
            averageApprovalHours,
            approvalRows.Count,
            departmentComparisonAvailable,
            volumeTrend,
            statusDistribution,
            departmentComparison,
            topRequestedItems);
    }

    private async Task<IReadOnlyCollection<RequisitionTopItemResponse>>
        GetTopRequestedItemsAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken)
    {
        if (requisitionIds.Count == 0)
            return [];

        var rows = await requisitions.RequisitionItems
            .AsNoTracking()
            .Where(item => requisitionIds.Contains(item.RequisitionId))
            .GroupBy(item => item.InventoryItemId)
            .Select(group => new
            {
                ItemId = group.Key,
                Quantity = group.Sum(item => item.QuantityRequested)
            })
            .OrderByDescending(row => row.Quantity)
            .Take(10)
            .ToListAsync(cancellationToken);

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

                return new RequisitionTopItemResponse(
                    row.ItemId,
                    details?.ItemCode ?? string.Empty,
                    details?.StockNumber ?? string.Empty,
                    details?.Name ?? "Unknown item",
                    details?.UnitName ?? string.Empty,
                    row.Quantity);
            })
            .ToList();
    }
}
