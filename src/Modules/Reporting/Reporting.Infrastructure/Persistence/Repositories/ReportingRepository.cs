using Delivery.Domain.Enums;
using Delivery.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Reporting.Application.DTOs;
using Reporting.Application.Interfaces;
using Organization.Infrastructure.Persistence;
using Reporting.Domain.Entities;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;

namespace Reporting.Infrastructure.Persistence.Repositories;

public sealed class ReportingRepository : IReportingRepository
{
    private readonly InventoryDbContext _context;
    private readonly RequisitionsDbContext _requisitionsContext;
    private readonly DeliveryDbContext _deliveryContext;
    private readonly OrganizationDbContext _organizationContext;

    public ReportingRepository(
        InventoryDbContext context,
        RequisitionsDbContext requisitionsContext,
        DeliveryDbContext deliveryContext,
        OrganizationDbContext organizationContext)
    {
        _context = context;
        _requisitionsContext = requisitionsContext;
        _deliveryContext = deliveryContext;
        _organizationContext = organizationContext;
    }

    public async Task<IReadOnlyCollection<InventoryStockReport>>
        GetInventoryStockReportAsync(
            Guid? inventoryItemId = null,
            Guid? warehouseId = null,
            Guid? storageLocationId = null,
            CancellationToken cancellationToken = default)
    {
        var query =
            from balance in _context.InventoryLocationStockBalances.AsNoTracking()
            join item in _context.InventoryItems.AsNoTracking()
                on balance.InventoryItemId equals item.Id
            join location in _context.StorageLocations.AsNoTracking()
                on balance.StorageLocationId equals location.Id
            join warehouse in _context.Warehouses.AsNoTracking()
                on location.WarehouseId equals warehouse.Id
            select new
            {
                Balance = balance,
                Item = item,
                Location = location,
                Warehouse = warehouse
            };

        if (inventoryItemId.HasValue)
        {
            query = query.Where(x =>
                x.Item.Id == inventoryItemId.Value);
        }

        if (warehouseId.HasValue)
        {
            query = query.Where(x =>
                x.Warehouse.Id == warehouseId.Value);
        }

        if (storageLocationId.HasValue)
        {
            query = query.Where(x =>
                x.Location.Id == storageLocationId.Value);
        }

        var results = await query
            .OrderBy(x => x.Warehouse.Name)
            .ThenBy(x => x.Location.Code)
            .ThenBy(x => x.Item.Name)
            .Select(x => new InventoryStockReport(
                x.Item.Id,
                x.Item.ItemCode,
                x.Item.Name,
                x.Warehouse.Id,
                x.Warehouse.Name,
                x.Location.Id,
                x.Location.Code,
                x.Balance.QuantityOnHand,
                x.Balance.LastUpdatedUtc))
            .ToListAsync(cancellationToken);

        return results;
    }

    public async Task<IReadOnlyCollection<LowStockReport>>
        GetLowStockReportAsync(
            CancellationToken cancellationToken = default)
        {
            var results = await (
                from balance in _context.InventoryStockBalances.AsNoTracking()
                join item in _context.InventoryItems.AsNoTracking()
                    on balance.InventoryItemId equals item.Id
                where balance.QuantityOnHand <= item.ReorderLevel
                orderby balance.QuantityOnHand, item.Name
                select new LowStockReport(
                    item.Id,
                    item.ItemCode,
                    item.Name,
                    balance.QuantityOnHand,
                    item.ReorderLevel,
                    balance.LastUpdatedUtc)
            ).ToListAsync(cancellationToken);

            return results;
    }

    public async Task<IReadOnlyCollection<StockMovementReport>>
        GetStockMovementReportAsync(
            Guid? inventoryItemId = null,
            DateTime? fromUtc = null,
            DateTime? toUtc = null,
            CancellationToken cancellationToken = default)
        {
            var query =
                from transaction in _context.InventoryStockTransactions.AsNoTracking()
                join item in _context.InventoryItems.AsNoTracking()
                    on transaction.InventoryItemId equals item.Id
                select new { Transaction = transaction, Item = item };

            if (inventoryItemId.HasValue)
            {
                query = query.Where(x =>
                    x.Item.Id == inventoryItemId.Value);
            }

            if (fromUtc.HasValue)
            {
                query = query.Where(x =>
                    x.Transaction.CreatedAtUtc >= fromUtc.Value);
            }

            if (toUtc.HasValue)
            {
                query = query.Where(x =>
                    x.Transaction.CreatedAtUtc <= toUtc.Value);
            }

            var results = await query
                .OrderByDescending(x => x.Transaction.CreatedAtUtc)
                .Select(x => new StockMovementReport(
                    x.Transaction.Id,
                    x.Item.Id,
                    x.Item.ItemCode,
                    x.Item.Name,
                    x.Transaction.TransactionType.ToString(),
                    x.Transaction.Quantity,
                    x.Transaction.QuantityBefore,
                    x.Transaction.QuantityAfter,
                    x.Transaction.ReferenceNumber,
                    x.Transaction.Remarks,
                    x.Transaction.StorageLocationId,
                    x.Transaction.CreatedAtUtc))
                .ToListAsync(cancellationToken);

            return results;
        }

    public async Task<IReadOnlyCollection<RequisitionReport>>
    GetRequisitionReportAsync(
        RequisitionReportRequest request,
        Guid? departmentId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.FromUtc.HasValue &&
            request.ToUtc.HasValue &&
            request.FromUtc.Value > request.ToUtc.Value)
        {
            throw new ArgumentException(
                "The start date must not be later than the end date.",
                nameof(request));
        }

        RequisitionStatus? status = null;

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (!Enum.TryParse<RequisitionStatus>(
                    request.Status,
                    true,
                    out var parsedStatus) ||
                !Enum.IsDefined(parsedStatus))
            {
                throw new ArgumentException(
                    "The specified requisition status is invalid.",
                    nameof(request));
            }

            status = parsedStatus;
        }

        var query =
            from requisition in _requisitionsContext.Requisitions.AsNoTracking()
            join item in _requisitionsContext.RequisitionItems.AsNoTracking()
                on requisition.Id equals item.RequisitionId
            select new
            {
                Requisition = requisition,
                Item = item
            };

        if (request.RequestedByEmployeeId.HasValue)
        {
            query = query.Where(x =>
                x.Requisition.RequestedByEmployeeId ==
                request.RequestedByEmployeeId.Value);
        }

        if (request.DepartmentId.HasValue)
        {
            query = query.Where(x =>
                x.Requisition.DepartmentId ==
                request.DepartmentId.Value);
        }

        // Department ownership scope resolved by the application layer. This
        // filter does not depend on anything the caller supplied.
        if (departmentId.HasValue)
        {
            query = query.Where(x =>
                x.Requisition.DepartmentId == departmentId.Value);
        }

        if (request.FiscalYearId.HasValue)
        {
            query = query.Where(x =>
                x.Requisition.FiscalYearId ==
                request.FiscalYearId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(x =>
                x.Requisition.Status == status.Value);
        }

        if (request.FromUtc.HasValue)
        {
            query = query.Where(x =>
                x.Requisition.RequestedAtUtc >= request.FromUtc.Value);
        }

        if (request.ToUtc.HasValue)
        {
            query = query.Where(x =>
                x.Requisition.RequestedAtUtc <= request.ToUtc.Value);
        }

        var records = await query
            .OrderByDescending(x => x.Requisition.RequestedAtUtc)
            .ThenBy(x => x.Requisition.RequisitionNumber)
            .ThenBy(x => x.Item.InventoryItemId)
            .Select(x => new
            {
                RequisitionId = x.Requisition.Id,
                x.Requisition.RequisitionNumber,
                x.Requisition.RequestedByEmployeeId,
                x.Requisition.DepartmentId,
                x.Requisition.FiscalYearId,
                x.Requisition.RequestedAtUtc,
                x.Requisition.Purpose,
                x.Requisition.Status,
                RequisitionItemId = x.Item.Id,
                x.Item.InventoryItemId,
                x.Item.QuantityRequested,
                ItemNotes = x.Item.Notes
            })
            .ToListAsync(cancellationToken);

        return records.Select(x => new RequisitionReport(
            x.RequisitionId,
            x.RequisitionNumber,
            x.RequestedByEmployeeId,
            x.DepartmentId,
            x.FiscalYearId,
            x.RequestedAtUtc,
            x.Purpose,
            x.Status.ToString(),
            x.RequisitionItemId,
            x.InventoryItemId,
            x.QuantityRequested,
            x.ItemNotes
        )).ToList();
    }

    public async Task<IReadOnlyCollection<DeliveryReport>> GetDeliveryReportAsync(
    DeliveryReportRequest request,
    Guid? departmentId,
    CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.FromUtc.HasValue &&
            request.ToUtc.HasValue &&
            request.FromUtc > request.ToUtc)
        {
            throw new ArgumentException(
                "FromUtc must be earlier than or equal to ToUtc.");
        }

        var query =
            from delivery in _deliveryContext.Deliveries.AsNoTracking()
            join item in _deliveryContext.DeliveryItems.AsNoTracking()
                on delivery.Id equals item.DeliveryId
            select new { delivery, item };

        if (request.RequisitionId.HasValue)
        {
            query = query.Where(x =>
                x.delivery.RequisitionId == request.RequisitionId.Value);
        }

        if (request.PreparedByEmployeeId.HasValue)
        {
            query = query.Where(x =>
                x.delivery.PreparedByEmployeeId ==
                request.PreparedByEmployeeId.Value);
        }

        if (request.DispatchedByEmployeeId.HasValue)
        {
            query = query.Where(x =>
                x.delivery.DispatchedByEmployeeId ==
                request.DispatchedByEmployeeId.Value);
        }

        if (request.FromUtc.HasValue)
        {
            query = query.Where(x =>
                x.delivery.CreatedAtUtc >= request.FromUtc.Value);
        }

        if (request.ToUtc.HasValue)
        {
            query = query.Where(x =>
                x.delivery.CreatedAtUtc <= request.ToUtc.Value);
        }

        // A delivery is department-owned through the requisition it was
        // created from. The department scope is resolved by the application
        // layer, so the source rows are filtered before any result is built.
        if (departmentId.HasValue)
        {
            var departmentRequisitionIds = await _requisitionsContext
                .Requisitions
                .AsNoTracking()
                .Where(requisition =>
                    requisition.DepartmentId == departmentId.Value)
                .Select(requisition => requisition.Id)
                .ToListAsync(cancellationToken);

            query = query.Where(x =>
                departmentRequisitionIds.Contains(x.delivery.RequisitionId));
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (!Enum.TryParse<DeliveryStatus>(
                    request.Status, true, out var status) ||
                !Enum.IsDefined(status))
            {
                throw new ArgumentException(
                    $"Invalid delivery status: {request.Status}");
            }

            query = query.Where(x => x.delivery.Status == status);
        }

        return await query
            .OrderByDescending(x => x.delivery.CreatedAtUtc)
            .Select(x => new DeliveryReport(
                x.delivery.Id,
                x.delivery.DeliveryNumber,
                x.delivery.RequisitionId,
                x.delivery.Status.ToString(),
                x.delivery.PreparedByEmployeeId,
                x.delivery.DispatchedByEmployeeId,
                x.delivery.CreatedAtUtc,
                x.delivery.ReadyForDispatchAtUtc,
                x.delivery.DispatchedAtUtc,
                x.delivery.Remarks,
                x.item.Id,
                x.item.InventoryItemId,
                x.item.StorageLocationId,
                x.item.QuantityPrepared))
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Calculates the monthly RSMI from persisted warehouse documents.
    /// </summary>
    /// <remarks>
    /// The quantity of an issuance line is its corrected quantity when a
    /// correction was recorded before the end of the reporting period,
    /// otherwise its original issued quantity. Quantities returned before
    /// the end of the period are subtracted. Correction stock movements are
    /// never counted as separate issuance documents.
    /// </remarks>
    public async Task<MonthlyRsmiReport> GetMonthlyRsmiReportAsync(
        MonthlyRsmiReportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Month is < 1 or > 12)
        {
            throw new ArgumentException(
                "The reporting month must be between 1 and 12.",
                nameof(request));
        }

        if (request.Year is < 1 or > 9999)
        {
            throw new ArgumentException(
                "The reporting year must be between 1 and 9999.",
                nameof(request));
        }

        var periodStart = new DateTime(
            request.Year, request.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var periodEnd = periodStart.AddMonths(1);

        var issuances = await _requisitionsContext.RequisitionIssuances
            .AsNoTracking()
            .Where(issuance =>
                issuance.Status == RequisitionIssuanceStatus.Issued &&
                issuance.IssuedAtUtc >= periodStart &&
                issuance.IssuedAtUtc < periodEnd)
            .Select(issuance => new
            {
                issuance.Id,
                issuance.IssuanceNumber,
                issuance.RequisitionId
            })
            .ToListAsync(cancellationToken);

        if (issuances.Count == 0)
        {
            return BuildRsmiReport(
                request,
                periodStart,
                periodEnd,
                Array.Empty<MonthlyRsmiReportLine>());
        }

        var issuanceIds = issuances.Select(issuance => issuance.Id).ToArray();

        var issuanceById = issuances.ToDictionary(issuance => issuance.Id);

        var issuanceItems = await _requisitionsContext.RequisitionIssuanceItems
            .AsNoTracking()
            .Where(item => issuanceIds.Contains(item.IssuanceDocumentId))
            .Select(item => new
            {
                item.Id,
                item.IssuanceDocumentId,
                item.InventoryItemId,
                item.QuantityIssued
            })
            .ToListAsync(cancellationToken);

        if (issuanceItems.Count == 0)
        {
            return BuildRsmiReport(
                request,
                periodStart,
                periodEnd,
                Array.Empty<MonthlyRsmiReportLine>());
        }

        var issuanceItemIds = issuanceItems.Select(item => item.Id).ToArray();

        // Corrections and returns only change the report when they were
        // recorded before the end of the reporting period.
        var correctionItems =
            await (from correction in _requisitionsContext
                       .RequisitionIssuanceCorrections.AsNoTracking()
                   join item in _requisitionsContext
                           .RequisitionIssuanceCorrectionItems.AsNoTracking()
                       on correction.Id equals item.CorrectionDocumentId
                   where issuanceIds.Contains(correction.IssuanceDocumentId) &&
                         correction.CorrectedAtUtc < periodEnd &&
                         issuanceItemIds.Contains(item.IssuanceItemId)
                   orderby correction.CorrectedAtUtc
                   select new
                   {
                       item.IssuanceItemId,
                       item.CorrectedQuantity
                   })
                .ToListAsync(cancellationToken);

        var correctedQuantities = new Dictionary<Guid, decimal>();

        foreach (var correctionItem in correctionItems)
        {
            // The current model allows one correction per issuance item, so
            // the latest recorded correction wins.
            correctedQuantities[correctionItem.IssuanceItemId] =
                correctionItem.CorrectedQuantity;
        }

        var returnedQuantities =
            await (from returnDocument in _requisitionsContext
                       .RequisitionIssuanceReturns.AsNoTracking()
                   join item in _requisitionsContext
                           .RequisitionIssuanceReturnItems.AsNoTracking()
                       on returnDocument.Id equals item.ReturnDocumentId
                   where issuanceIds.Contains(returnDocument.IssuanceDocumentId) &&
                         returnDocument.ReturnedAtUtc < periodEnd &&
                         issuanceItemIds.Contains(item.IssuanceItemId)
                   group item by item.IssuanceItemId into returned
                   select new
                   {
                       IssuanceItemId = returned.Key,
                       Quantity = returned.Sum(item => item.QuantityReturned)
                   })
                .ToListAsync(cancellationToken);

        var returnedByItem = returnedQuantities.ToDictionary(
            item => item.IssuanceItemId,
            item => item.Quantity);

        var requisitionIds = issuances
            .Select(issuance => issuance.RequisitionId)
            .Distinct()
            .ToArray();

        var requisitions = await _requisitionsContext.Requisitions
            .AsNoTracking()
            .Where(requisition => requisitionIds.Contains(requisition.Id))
            .Select(requisition => new
            {
                requisition.Id,
                requisition.RequisitionNumber,
                requisition.DepartmentId
            })
            .ToListAsync(cancellationToken);

        var requisitionById = requisitions.ToDictionary(
            requisition => requisition.Id);

        var departmentIds = requisitions
            .Select(requisition => requisition.DepartmentId)
            .Distinct()
            .ToArray();

        var departmentCodes = await _organizationContext.Departments
            .AsNoTracking()
            .Where(department => departmentIds.Contains(department.Id))
            .Select(department => new { department.Id, department.Code })
            .ToListAsync(cancellationToken);

        var departmentCodeById = departmentCodes.ToDictionary(
            department => department.Id,
            department => department.Code);

        var inventoryItemIds = issuanceItems
            .Select(item => item.InventoryItemId)
            .Distinct()
            .ToArray();

        var inventoryItems = await _context.InventoryItems
            .AsNoTracking()
            .Where(item => inventoryItemIds.Contains(item.Id))
            .Select(item => new
            {
                item.Id,
                item.StockNumber,
                item.Name,
                item.UnitOfMeasureId
            })
            .ToListAsync(cancellationToken);

        var inventoryItemById = inventoryItems.ToDictionary(
            item => item.Id);

        var unitOfMeasureIds = inventoryItems
            .Select(item => item.UnitOfMeasureId)
            .Distinct()
            .ToArray();

        var units = await _context.UnitsOfMeasure
            .AsNoTracking()
            .Where(unit => unitOfMeasureIds.Contains(unit.Id))
            .Select(unit => new { unit.Id, unit.Name })
            .ToListAsync(cancellationToken);

        var unitNameById = units.ToDictionary(
            unit => unit.Id,
            unit => unit.Name);

        var lines = issuanceItems
            .GroupBy(item => new
            {
                RequisitionId = issuanceById[item.IssuanceDocumentId]
                    .RequisitionId,
                item.InventoryItemId
            })
            .Select(group =>
            {
                var quantityIssued = group.Sum(item =>
                {
                    var effectiveQuantity = correctedQuantities
                        .TryGetValue(item.Id, out var correctedQuantity)
                        ? correctedQuantity
                        : item.QuantityIssued;

                    var returnedQuantity = returnedByItem
                        .GetValueOrDefault(item.Id, 0m);

                    return effectiveQuantity - returnedQuantity;
                });

                var referenceNumbers = group
                    .Select(item => issuanceById[item.IssuanceDocumentId]
                        .IssuanceNumber)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(number => number, StringComparer.Ordinal)
                    .ToArray();

                var requisition = requisitionById[group.Key.RequisitionId];

                var inventoryItem = inventoryItemById
                    .GetValueOrDefault(group.Key.InventoryItemId);

                var unitOfMeasure = inventoryItem is null
                    ? string.Empty
                    : unitNameById.GetValueOrDefault(
                        inventoryItem.UnitOfMeasureId,
                        string.Empty);

                return new MonthlyRsmiReportLine(
                    group.Key.RequisitionId,
                    requisition.RequisitionNumber,
                    departmentCodeById.GetValueOrDefault(
                        requisition.DepartmentId),
                    string.Join(", ", referenceNumbers),
                    inventoryItem?.StockNumber ?? string.Empty,
                    inventoryItem?.Name ?? string.Empty,
                    unitOfMeasure,
                    quantityIssued);
            })
            .OrderBy(line => line.RisNumber)
            .ThenBy(line => line.StockNumber)
            .ToList();

        return BuildRsmiReport(
            request,
            periodStart,
            periodEnd,
            lines);
    }

    private static MonthlyRsmiReport BuildRsmiReport(
        MonthlyRsmiReportRequest request,
        DateTime periodStart,
        DateTime periodEnd,
        IReadOnlyCollection<MonthlyRsmiReportLine> lines)
    {
        var reportNumber =
            $"RSMI-{request.Year:0000}{request.Month:00}";

        return new MonthlyRsmiReport(
            request.EntityName,
            request.FundCluster,
            request.Year,
            request.Month,
            periodStart,
            periodEnd,
            reportNumber,
            DateTime.UtcNow,
            lines);
    }

    public async Task<InventoryOverviewSummary>
    GetInventoryOverviewSummaryAsync(
        CancellationToken cancellationToken = default)
    {
        var totalInventoryItems = await _context.InventoryItems
            .CountAsync(cancellationToken);

        var totalStockBalances = await _context.InventoryStockBalances
            .CountAsync(cancellationToken);

        var stockByItem =
            from item in _context.InventoryItems
            join balance in _context.InventoryStockBalances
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

        var lowStockItemCount = await stockByItem
            .CountAsync(
                x => x.QuantityOnHand > 0 &&
                     x.QuantityOnHand <= x.ReorderLevel,
                cancellationToken);

        var outOfStockItemCount = await stockByItem
            .CountAsync(
                x => x.QuantityOnHand <= 0,
                cancellationToken);

        return new InventoryOverviewSummary(
            totalInventoryItems,
            totalStockBalances,
            lowStockItemCount,
            outOfStockItemCount);
    }

    /// <remarks>
    /// The counts only include the requisitions of the requested department. A
    /// <paramref name="departmentId"/> of <see langword="null"/> means no
    /// department restriction, which the application layer grants only to
    /// callers with cross-department read access.
    /// </remarks>
    public async Task<IReadOnlyCollection<RequisitionStatusSummary>>
        GetRequisitionStatusSummaryAsync(
            Guid? departmentId,
            CancellationToken cancellationToken = default)
    {
        var requisitions = _requisitionsContext.Requisitions
            .AsNoTracking();

        if (departmentId.HasValue)
        {
            requisitions = requisitions.Where(requisition =>
                requisition.DepartmentId == departmentId.Value);
        }

        var groupedCounts = await requisitions
            .GroupBy(requisition => requisition.Status)
            .Select(group => new
            {
                Status = group.Key,
                Count = group.Count()
            })
            .ToListAsync(cancellationToken);

        return groupedCounts
            .Select(group => new RequisitionStatusSummary(
                group.Status.ToString(),
                group.Count))
            .OrderBy(summary => summary.Status)
            .ToList();
    }
}