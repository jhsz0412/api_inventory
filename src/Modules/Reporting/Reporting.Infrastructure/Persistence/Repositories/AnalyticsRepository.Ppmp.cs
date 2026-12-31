using Microsoft.EntityFrameworkCore;
using Planning.Domain.Enums;
using Requisitions.Domain.Enums;
using Reporting.Application.DTOs.Analytics;

namespace Reporting.Infrastructure.Persistence.Repositories;

public partial class AnalyticsRepository
{
    public async Task<PpmpAnalyticsResponse> GetPpmpAsync(
        AnalyticsQueryScope scope,
        CancellationToken cancellationToken = default)
    {
        var ppmpsQuery = planning.Ppmps
            .AsNoTracking()
            .Include(ppmp => ppmp.Items)
            .Where(ppmp => ppmp.Status == PpmpStatus.Approved);

        if (scope.FiscalYearId.HasValue)
        {
            var fiscalYearId = scope.FiscalYearId.Value;
            ppmpsQuery = ppmpsQuery.Where(ppmp =>
                ppmp.FiscalYearId == fiscalYearId);
        }

        if (scope.DepartmentId.HasValue)
        {
            var departmentId = scope.DepartmentId.Value;
            ppmpsQuery = ppmpsQuery.Where(ppmp =>
                ppmp.DepartmentId == departmentId);
        }

        var ppmps = await ppmpsQuery.ToListAsync(cancellationToken);

        var ppmpItemIds = ppmps
            .SelectMany(ppmp => ppmp.Items)
            .Select(item => item.Id)
            .Distinct()
            .ToList();

        var usageRows = ppmpItemIds.Count == 0
            ? []
            : await (
                from item in requisitions.RequisitionItems.AsNoTracking()
                join requisition in requisitions.Requisitions.AsNoTracking()
                    on item.RequisitionId equals requisition.Id
                where ppmpItemIds.Contains(item.PPMPItemId) &&
                      (requisition.Status == RequisitionStatus.Submitted ||
                       requisition.Status == RequisitionStatus.Approved ||
                       requisition.Status == RequisitionStatus.FulfillmentInProgress ||
                       requisition.Status == RequisitionStatus.Fulfilled)
                select new
                {
                    item.PPMPItemId,
                    item.QuantityRequested,
                    item.FulfilledQuantity,
                    requisition.Status
                })
                .ToListAsync(cancellationToken);

        var committedByItem = new Dictionary<Guid, (decimal Reserved, decimal Fulfilled)>();

        foreach (var group in usageRows.GroupBy(row => row.PPMPItemId))
        {
            decimal reserved = 0m;
            decimal fulfilled = 0m;

            foreach (var row in group)
            {
                var fulfilledQuantity = row.Status == RequisitionStatus.Fulfilled
                    ? (row.FulfilledQuantity > 0m
                        ? row.FulfilledQuantity
                        : row.QuantityRequested)
                    : row.FulfilledQuantity;

                var outstanding = Math.Max(
                    0m,
                    row.QuantityRequested - fulfilledQuantity);

                fulfilled += fulfilledQuantity;

                if (row.Status != RequisitionStatus.Fulfilled)
                    reserved += outstanding;
            }

            committedByItem[group.Key] = (reserved, fulfilled);
        }

        var inventoryItemIds = ppmps
            .SelectMany(ppmp => ppmp.Items)
            .Select(ppmpItem => ppmpItem.InventoryItemId)
            .Distinct()
            .ToList();

        var inventoryItems = await inventory.InventoryItems
            .AsNoTracking()
            .Where(item => inventoryItemIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellationToken);

        var units = await inventory.UnitsOfMeasure
            .AsNoTracking()
            .ToDictionaryAsync(unit => unit.Id, cancellationToken);

        var departments = await organization.Departments
            .AsNoTracking()
            .ToDictionaryAsync(department => department.Id, cancellationToken);

        var fiscalYears = await planning.FiscalYears
            .AsNoTracking()
            .ToDictionaryAsync(fiscalYear => fiscalYear.Id, cancellationToken);

        decimal plannedQuantity = 0m;
        decimal utilizedQuantity = 0m;
        decimal remainingQuantity = 0m;

        var fullyUtilizedItems = 0;
        var partiallyUtilizedItems = 0;
        var notUtilizedItems = 0;

        var fiscalYearGroups = new Dictionary<Guid, (string Code, string Name, decimal Planned, decimal Utilized)>();
        var departmentGroups = new Dictionary<Guid, (string Code, string Name, decimal Planned, decimal Utilized)>();
        var topItemAggregates = new Dictionary<Guid, (decimal Approved, decimal Fulfilled)>();

        foreach (var ppmp in ppmps)
        {
            foreach (var item in ppmp.Items)
            {
                var approved = item.ApprovedQuantity ?? 0m;
                committedByItem.TryGetValue(item.Id, out var committed);
                var fulfilled = committed.Fulfilled;
                var reserved = committed.Reserved;
                var remaining = Math.Max(0m, approved - reserved - fulfilled);

                plannedQuantity += approved;
                utilizedQuantity += fulfilled;
                remainingQuantity += remaining;

                if (approved <= 0m)
                {
                    notUtilizedItems++;
                }
                else if (fulfilled >= approved)
                {
                    fullyUtilizedItems++;
                }
                else if (fulfilled > 0m)
                {
                    partiallyUtilizedItems++;
                }
                else
                {
                    notUtilizedItems++;
                }

                if (!fiscalYearGroups.TryGetValue(
                    ppmp.FiscalYearId,
                    out var fiscalGroup))
                {
                    fiscalGroup = (
                        fiscalYears.TryGetValue(ppmp.FiscalYearId, out var fiscalYear)
                        ? fiscalYear.Code
                        : string.Empty,
                    fiscalYears.TryGetValue(ppmp.FiscalYearId, out fiscalYear)
                        ? fiscalYear.Name
                        : string.Empty,
                        0m,
                        0m);
                }

                fiscalGroup.Planned += approved;
                fiscalGroup.Utilized += fulfilled;
                fiscalYearGroups[ppmp.FiscalYearId] = fiscalGroup;

                if (!departmentGroups.TryGetValue(
                    ppmp.DepartmentId,
                    out var departmentGroup))
                {
                    departments.TryGetValue(ppmp.DepartmentId, out var department);
                    departmentGroup = (
                        department?.Code ?? string.Empty,
                        department?.Name ?? string.Empty,
                        0m,
                        0m);
                }

                departmentGroup.Planned += approved;
                departmentGroup.Utilized += fulfilled;
                departmentGroups[ppmp.DepartmentId] = departmentGroup;

                if (!topItemAggregates.TryGetValue(
                    item.InventoryItemId,
                    out var aggregate))
                {
                    aggregate = (0m, 0m);
                }

                aggregate.Approved += approved;
                aggregate.Fulfilled += fulfilled;
                topItemAggregates[item.InventoryItemId] = aggregate;
            }
        }

        var byFiscalYear = fiscalYearGroups
            .Select(entry => new PpmpFiscalYearUtilizationResponse(
                entry.Key,
                entry.Value.Code,
                entry.Value.Name,
                entry.Value.Planned,
                entry.Value.Utilized,
                entry.Value.Planned > 0m
                    ? decimal.Round(
                        entry.Value.Utilized * 100m / entry.Value.Planned,
                        2,
                        MidpointRounding.AwayFromZero)
                    : null))
            .ToList();

        var departmentComparisonAvailable = scope.IsGlobal;

        var byDepartment = departmentComparisonAvailable
            ? departmentGroups
                .Select(entry => new PpmpDepartmentUtilizationResponse(
                    entry.Key,
                    entry.Value.Code,
                    entry.Value.Name,
                    entry.Value.Planned,
                    entry.Value.Utilized,
                    entry.Value.Planned > 0m
                        ? decimal.Round(
                            entry.Value.Utilized * 100m / entry.Value.Planned,
                            2,
                            MidpointRounding.AwayFromZero)
                        : null))
                .ToList()
            : [];

        var topItems = topItemAggregates
            .OrderByDescending(entry => entry.Value.Fulfilled)
            .ThenByDescending(entry => entry.Value.Approved)
            .Take(10)
            .Select(entry =>
            {
                inventoryItems.TryGetValue(entry.Key, out var inventoryItem);
                var approved = entry.Value.Approved;
                var fulfilled = entry.Value.Fulfilled;

                return new PpmpTopItemUtilizationResponse(
                    entry.Key,
                    inventoryItem?.ItemCode ?? string.Empty,
                    inventoryItem?.StockNumber ?? string.Empty,
                    inventoryItem?.Name ?? string.Empty,
                    units.TryGetValue(inventoryItem?.UnitOfMeasureId ?? Guid.Empty, out var unit)
                        ? unit.Code
                        : string.Empty,
                    approved,
                    fulfilled,
                    approved > 0m
                        ? decimal.Round(
                            fulfilled * 100m / approved,
                            2,
                            MidpointRounding.AwayFromZero)
                        : null);
            })
            .ToList();

        var utilizationStatus = new List<AnalyticsStatusCountResponse>
        {
            new("Fully utilized", fullyUtilizedItems),
            new("Partially utilized", partiallyUtilizedItems),
            new("Not utilized", notUtilizedItems)
        };

        decimal? utilizationPercentage = plannedQuantity > 0m
            ? decimal.Round(
                utilizedQuantity * 100m / plannedQuantity,
                2,
                MidpointRounding.AwayFromZero)
            : null;

        return new PpmpAnalyticsResponse(
            scope.AccessScope,
            scope.FromUtc,
            scope.ToUtc,
            ppmps.Count,
            plannedQuantity,
            utilizedQuantity,
            remainingQuantity,
            utilizationPercentage,
            departmentComparisonAvailable,
            byFiscalYear,
            byDepartment,
            topItems,
            utilizationStatus);
    }
}
