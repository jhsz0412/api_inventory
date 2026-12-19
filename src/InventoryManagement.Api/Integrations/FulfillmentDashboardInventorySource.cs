using System.Linq.Expressions;
using Fulfillment.Application.Contracts;
using Fulfillment.Application.DTOs;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Builds the dashboard inventory projection in the API host. It combines
/// Inventory totals and stock movements with Requisitions links and
/// Organization department names so the Fulfillment module keeps its own
/// DbContext boundary.
///
/// When a requesting department is supplied, stock movements and recent
/// requisitions are restricted to documents belonging to requisitions owned by
/// that department. Inventory aggregate totals are shared operational data.
/// </summary>
public sealed class FulfillmentDashboardInventorySource(
    InventoryDbContext inventory,
    RequisitionsDbContext requisitions,
    OrganizationDbContext organization)
    : IFulfillmentDashboardInventorySource
{
    private const int RecentMovementLimit = 10;
    private const int RecentRequisitionLimit = 8;
    private const int ReferenceChunkSize = 100;

    public async Task<FulfillmentDashboardInventoryResponse> GetAsync(
        Guid? requestingDepartmentId,
        CancellationToken cancellationToken = default)
    {
        var totalItems = await inventory.InventoryItems
            .AsNoTracking()
            .CountAsync(cancellationToken);

        var totalStockBalances = await inventory.InventoryStockBalances
            .AsNoTracking()
            .CountAsync(cancellationToken);

        var totalQuantityOnHand = await inventory.InventoryStockBalances
            .AsNoTracking()
            .SumAsync(
                balance => (decimal?)balance.QuantityOnHand,
                cancellationToken) ?? 0m;

        // Match the reporting overview semantics: an item without a balance
        // row has zero stock, low stock excludes zero, and out of stock
        // includes items with no balance or a zero balance.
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

        var lowStockItems = await stockByItem.CountAsync(
            row => row.QuantityOnHand > 0 &&
                   row.QuantityOnHand <= row.ReorderLevel,
            cancellationToken);

        var outOfStockItems = await stockByItem.CountAsync(
            row => row.QuantityOnHand <= 0,
            cancellationToken);

        var recentRequisitions = await GetRecentRequisitionsAsync(
            requestingDepartmentId,
            cancellationToken);

        var recentMovements = await GetRecentStockMovementsAsync(
            requestingDepartmentId,
            cancellationToken);

        return new FulfillmentDashboardInventoryResponse(
            totalItems,
            totalStockBalances,
            lowStockItems,
            outOfStockItems,
            totalQuantityOnHand,
            recentMovements,
            recentRequisitions);
    }

    private async Task<IReadOnlyCollection<
        FulfillmentDashboardRequisitionActivityResponse>>
        GetRecentRequisitionsAsync(
            Guid? requestingDepartmentId,
            CancellationToken cancellationToken)
    {
        var query = requisitions.Requisitions.AsNoTracking();

        if (requestingDepartmentId is Guid departmentId)
        {
            query = query.Where(requisition =>
                requisition.DepartmentId == departmentId);
        }

        var rows = await query
            .OrderByDescending(requisition => requisition.RequestedAtUtc)
            .ThenBy(requisition => requisition.RequisitionNumber)
            .Take(RecentRequisitionLimit)
            .Select(requisition => new
            {
                requisition.Id,
                requisition.RequisitionNumber,
                requisition.DepartmentId,
                requisition.Status,
                requisition.RequestedAtUtc,
                requisition.Purpose,
                ItemCount = requisition.Items.Count
            })
            .ToArrayAsync(cancellationToken);

        if (rows.Length == 0)
            return [];

        var departmentIds = rows
            .Select(row => row.DepartmentId)
            .Distinct()
            .ToArray();

        var departments = await organization.Departments
            .AsNoTracking()
            .Where(department => departmentIds.Contains(department.Id))
            .Select(department => new { department.Id, department.Name })
            .ToArrayAsync(cancellationToken);

        var departmentNames = departments.ToDictionary(
            department => department.Id,
            department => department.Name);

        return rows
            .Select(row => new FulfillmentDashboardRequisitionActivityResponse(
                row.Id,
                row.RequisitionNumber,
                departmentNames.GetValueOrDefault(row.DepartmentId),
                row.Status.ToString(),
                row.RequestedAtUtc,
                row.ItemCount,
                row.Purpose))
            .ToArray();
    }

    private async Task<IReadOnlyCollection<
        FulfillmentDashboardStockMovementResponse>>
        GetRecentStockMovementsAsync(
            Guid? requestingDepartmentId,
            CancellationToken cancellationToken)
    {
        IReadOnlyCollection<InventoryStockTransaction> transactions;

        if (requestingDepartmentId is Guid departmentId)
        {
            transactions = await GetDepartmentStockMovementsAsync(
                departmentId,
                cancellationToken);
        }
        else
        {
            transactions = await inventory.InventoryStockTransactions
                .AsNoTracking()
                .OrderByDescending(transaction => transaction.CreatedAtUtc)
                .ThenByDescending(transaction => transaction.Id)
                .Take(RecentMovementLimit)
                .ToArrayAsync(cancellationToken);
        }

        if (transactions.Count == 0)
            return [];

        var itemIds = transactions
            .Select(transaction => transaction.InventoryItemId)
            .Distinct()
            .ToArray();

        var items = await inventory.InventoryItems
            .AsNoTracking()
            .Where(item => itemIds.Contains(item.Id))
            .Select(item => new { item.Id, item.ItemCode, item.Name })
            .ToArrayAsync(cancellationToken);

        var itemsById = items.ToDictionary(item => item.Id);

        var locationIds = transactions
            .Where(transaction => transaction.StorageLocationId.HasValue)
            .Select(transaction => transaction.StorageLocationId!.Value)
            .Distinct()
            .ToArray();

        var locations = await inventory.StorageLocations
            .AsNoTracking()
            .Where(location => locationIds.Contains(location.Id))
            .Select(location => new
            {
                location.Id,
                location.Code,
                location.Name
            })
            .ToArrayAsync(cancellationToken);

        var locationsById = locations.ToDictionary(location => location.Id);

        var requisitionLinks = await ResolveRequisitionLinksAsync(
            transactions,
            requestingDepartmentId,
            cancellationToken);

        return transactions
            .Select(transaction =>
            {
                var item = itemsById.GetValueOrDefault(
                    transaction.InventoryItemId);
                var location = transaction.StorageLocationId is Guid locationId
                    ? locationsById.GetValueOrDefault(locationId)
                    : null;
                var hasLink = requisitionLinks.TryGetValue(
                    transaction.Id,
                    out var link);

                return new FulfillmentDashboardStockMovementResponse(
                    transaction.Id,
                    transaction.InventoryItemId,
                    item?.ItemCode ?? string.Empty,
                    item?.Name ?? string.Empty,
                    transaction.TransactionType.ToString(),
                    transaction.Quantity,
                    transaction.QuantityBefore,
                    transaction.QuantityAfter,
                    transaction.ReferenceNumber,
                    transaction.Remarks,
                    location?.Code,
                    location?.Name,
                    hasLink ? link.RequisitionId : null,
                    hasLink ? link.RequisitionNumber : null,
                    transaction.CreatedAtUtc);
            })
            .ToArray();
    }

    private async Task<IReadOnlyCollection<InventoryStockTransaction>>
        GetDepartmentStockMovementsAsync(
            Guid departmentId,
            CancellationToken cancellationToken)
    {
        var requisitionIds = await requisitions.Requisitions
            .AsNoTracking()
            .Where(requisition => requisition.DepartmentId == departmentId)
            .Select(requisition => requisition.Id)
            .ToArrayAsync(cancellationToken);

        if (requisitionIds.Length == 0)
            return [];

        var issuanceNumbers = await requisitions.RequisitionIssuances
            .AsNoTracking()
            .Where(issuance => requisitionIds.Contains(issuance.RequisitionId))
            .Select(issuance => issuance.IssuanceNumber)
            .ToArrayAsync(cancellationToken);

        var returnReferences = await requisitions.RequisitionIssuanceReturns
            .AsNoTracking()
            .Where(returnDocument =>
                requisitionIds.Contains(returnDocument.RequisitionId))
            .Select(returnDocument => returnDocument.ReferenceNumber)
            .ToArrayAsync(cancellationToken);

        var correctionReferences = await requisitions
            .RequisitionIssuanceCorrections
            .AsNoTracking()
            .Where(correction =>
                requisitionIds.Contains(correction.RequisitionId))
            .Select(correction => correction.ReferenceNumber)
            .ToArrayAsync(cancellationToken);

        var referencePrefixes = returnReferences
            .Concat(correctionReferences)
            .Where(reference => !string.IsNullOrWhiteSpace(reference))
            .Select(reference => $"{reference}-")
            .ToArray();

        return await GetTransactionsByReferencesAsync(
            issuanceNumbers,
            referencePrefixes,
            RecentMovementLimit,
            cancellationToken);
    }

    private async Task<IReadOnlyCollection<InventoryStockTransaction>>
        GetTransactionsByReferencesAsync(
            IReadOnlyCollection<string> exactReferences,
            IReadOnlyCollection<string> referencePrefixes,
            int limit,
            CancellationToken cancellationToken)
    {
        var exact = exactReferences
            .Where(reference => !string.IsNullOrWhiteSpace(reference))
            .Distinct()
            .ToArray();
        var prefixes = referencePrefixes
            .Where(reference => !string.IsNullOrWhiteSpace(reference))
            .Distinct()
            .ToArray();

        if (exact.Length == 0 && prefixes.Length == 0)
            return [];

        var matches = new Dictionary<Guid, InventoryStockTransaction>();

        foreach (var chunk in exact.Chunk(ReferenceChunkSize))
        {
            var predicate = BuildReferencePredicate(chunk, []);
            var rows = await inventory.InventoryStockTransactions
                .AsNoTracking()
                .Where(predicate)
                .OrderByDescending(transaction => transaction.CreatedAtUtc)
                .ThenByDescending(transaction => transaction.Id)
                .Take(limit)
                .ToArrayAsync(cancellationToken);

            foreach (var row in rows)
                matches.TryAdd(row.Id, row);
        }

        foreach (var chunk in prefixes.Chunk(ReferenceChunkSize))
        {
            var predicate = BuildReferencePredicate([], chunk);
            var rows = await inventory.InventoryStockTransactions
                .AsNoTracking()
                .Where(predicate)
                .OrderByDescending(transaction => transaction.CreatedAtUtc)
                .ThenByDescending(transaction => transaction.Id)
                .Take(limit)
                .ToArrayAsync(cancellationToken);

            foreach (var row in rows)
                matches.TryAdd(row.Id, row);
        }

        return matches.Values
            .OrderByDescending(transaction => transaction.CreatedAtUtc)
            .ThenByDescending(transaction => transaction.Id)
            .Take(limit)
            .ToArray();
    }

    private static Expression<Func<InventoryStockTransaction, bool>>
        BuildReferencePredicate(
            IReadOnlyCollection<string> exactReferences,
            IReadOnlyCollection<string> referencePrefixes)
    {
        var parameter = Expression.Parameter(
            typeof(InventoryStockTransaction),
            "transaction");
        var reference = Expression.Property(
            parameter,
            nameof(InventoryStockTransaction.ReferenceNumber));

        Expression? body = null;

        foreach (var exact in exactReferences)
        {
            var equals = Expression.Equal(
                reference,
                Expression.Constant(exact));

            body = body is null ? equals : Expression.OrElse(body, equals);
        }

        foreach (var prefix in referencePrefixes)
        {
            var notNull = Expression.NotEqual(
                reference,
                Expression.Constant(null, typeof(string)));
            var startsWith = Expression.Call(
                reference,
                typeof(string).GetMethod(
                    nameof(string.StartsWith),
                    [typeof(string)])!,
                Expression.Constant(prefix));
            var condition = Expression.AndAlso(notNull, startsWith);

            body = body is null
                ? condition
                : Expression.OrElse(body, condition);
        }

        return body is null
            ? _ => false
            : Expression.Lambda<Func<InventoryStockTransaction, bool>>(
                body,
                parameter);
    }

    private async Task<IReadOnlyDictionary<
        Guid,
        (Guid RequisitionId, string RequisitionNumber)>>
        ResolveRequisitionLinksAsync(
            IReadOnlyCollection<InventoryStockTransaction> transactions,
            Guid? requestingDepartmentId,
            CancellationToken cancellationToken)
    {
        var references = transactions
            .Where(transaction =>
                !string.IsNullOrWhiteSpace(transaction.ReferenceNumber))
            .Select(transaction => transaction.ReferenceNumber!)
            .Distinct()
            .ToArray();

        if (references.Length == 0)
            return new Dictionary<
                Guid,
                (Guid RequisitionId, string RequisitionNumber)>();

        var baseReferences = references
            .Select(TryGetBaseReference)
            .Where(reference => reference is not null)
            .Select(reference => reference!)
            .Distinct()
            .ToArray();

        var issuanceRows = await requisitions.RequisitionIssuances
            .AsNoTracking()
            .Where(issuance => references.Contains(issuance.IssuanceNumber))
            .Select(issuance => new
            {
                issuance.IssuanceNumber,
                issuance.RequisitionId
            })
            .ToArrayAsync(cancellationToken);

        var returnRows = await requisitions.RequisitionIssuanceReturns
            .AsNoTracking()
            .Where(returnDocument =>
                baseReferences.Contains(returnDocument.ReferenceNumber))
            .Select(returnDocument => new
            {
                returnDocument.ReferenceNumber,
                returnDocument.RequisitionId
            })
            .ToArrayAsync(cancellationToken);

        var correctionRows = await requisitions.RequisitionIssuanceCorrections
            .AsNoTracking()
            .Where(correction =>
                baseReferences.Contains(correction.ReferenceNumber))
            .Select(correction => new
            {
                correction.ReferenceNumber,
                correction.RequisitionId
            })
            .ToArrayAsync(cancellationToken);

        var linkedRequisitionIds = issuanceRows
            .Select(row => row.RequisitionId)
            .Concat(returnRows.Select(row => row.RequisitionId))
            .Concat(correctionRows.Select(row => row.RequisitionId))
            .Distinct()
            .ToArray();

        if (linkedRequisitionIds.Length == 0)
            return new Dictionary<
                Guid,
                (Guid RequisitionId, string RequisitionNumber)>();

        var linkedRequisitions = await requisitions.Requisitions
            .AsNoTracking()
            .Where(requisition =>
                linkedRequisitionIds.Contains(requisition.Id))
            .Select(requisition => new
            {
                requisition.Id,
                requisition.RequisitionNumber,
                requisition.DepartmentId
            })
            .ToArrayAsync(cancellationToken);

        var requisitionsById = linkedRequisitions.ToDictionary(
            requisition => requisition.Id);

        var issuancesByReference = issuanceRows
            .GroupBy(row => row.IssuanceNumber)
            .ToDictionary(
                group => group.Key,
                group => group.First().RequisitionId);
        var returnsByReference = returnRows
            .GroupBy(row => row.ReferenceNumber)
            .ToDictionary(
                group => group.Key,
                group => group.First().RequisitionId);
        var correctionsByReference = correctionRows
            .GroupBy(row => row.ReferenceNumber)
            .ToDictionary(
                group => group.Key,
                group => group.First().RequisitionId);

        var links = new Dictionary<
            Guid,
            (Guid RequisitionId, string RequisitionNumber)>();

        foreach (var transaction in transactions)
        {
            if (string.IsNullOrWhiteSpace(transaction.ReferenceNumber))
                continue;

            var reference = transaction.ReferenceNumber;

            Guid? requisitionId = null;

            if (issuancesByReference.TryGetValue(reference, out var issuanceId))
            {
                requisitionId = issuanceId;
            }
            else
            {
                var baseReference = TryGetBaseReference(reference);

                if (baseReference is not null &&
                    returnsByReference.TryGetValue(
                        baseReference,
                        out var returnId))
                {
                    requisitionId = returnId;
                }
                else if (baseReference is not null &&
                    correctionsByReference.TryGetValue(
                        baseReference,
                        out var correctionId))
                {
                    requisitionId = correctionId;
                }
            }

            if (requisitionId is not Guid id ||
                !requisitionsById.TryGetValue(id, out var requisition))
            {
                continue;
            }

            // Defense in depth: even if a reference collided with another
            // department's document, a requesting dashboard never links it.
            if (requestingDepartmentId is Guid departmentId &&
                requisition.DepartmentId != departmentId)
            {
                continue;
            }

            links[transaction.Id] = (
                requisition.Id,
                requisition.RequisitionNumber);
        }

        return links;
    }

    private static string? TryGetBaseReference(string? reference)
    {
        if (string.IsNullOrWhiteSpace(reference))
            return null;

        var lastDash = reference.LastIndexOf('-');

        if (lastDash <= 0 || lastDash == reference.Length - 1)
            return null;

        var suffix = reference[(lastDash + 1)..];

        if (!suffix.All(char.IsDigit))
            return null;

        return reference[..lastDash];
    }
}
