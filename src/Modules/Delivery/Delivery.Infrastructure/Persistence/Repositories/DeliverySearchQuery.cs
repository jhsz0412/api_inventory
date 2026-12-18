using Delivery.Application.Interfaces;
using Delivery.Application.Search;
using Microsoft.EntityFrameworkCore;

namespace Delivery.Infrastructure.Persistence.Repositories;

public sealed class DeliverySearchQuery(
    DeliveryDbContext context,
    IRequisitionDeliveryLookup requisitionLookup) : IDeliverySearchQuery
{
    private const int CandidateLimit = 200;

    public async Task<IReadOnlyList<DeliverySearchResult>> SearchAsync(
        string query,
        Guid? departmentId,
        bool hasGlobalAccess,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var term = (query ?? string.Empty).Trim().ToLowerInvariant();

        if (term.Length == 0 || limit <= 0)
        {
            return [];
        }

        if (!hasGlobalAccess && departmentId is null)
        {
            return [];
        }

        // Related requisition numbers are resolved in one batch through the
        // delivery module's existing lookup boundary.
        var matchingRequisitions = await requisitionLookup.SearchRequisitionsAsync(
            term,
            CandidateLimit,
            cancellationToken);

        var matchingRequisitionIds = matchingRequisitions
            .Select(requisition => requisition.RequisitionId)
            .ToArray();

        var candidates = await context.Deliveries
            .AsNoTracking()
            .Where(delivery =>
                delivery.DeliveryNumber.ToLower().Contains(term)
                || (hasGlobalAccess && delivery.Remarks != null
                    && delivery.Remarks.ToLower().Contains(term))
                || matchingRequisitionIds.Contains(delivery.RequisitionId))
            .OrderByDescending(delivery => delivery.CreatedAtUtc)
            .Take(CandidateLimit)
            .Select(delivery => new
            {
                delivery.Id,
                delivery.DeliveryNumber,
                delivery.RequisitionId,
                delivery.Status,
                delivery.Remarks
            })
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0)
        {
            return [];
        }

        var requisitionsById = await requisitionLookup.GetRequisitionsAsync(
            candidates.Select(candidate => candidate.RequisitionId).Distinct().ToArray(),
            cancellationToken);

        var results = new List<DeliverySearchResult>(limit);

        foreach (var candidate in candidates)
        {
            requisitionsById.TryGetValue(
                candidate.RequisitionId,
                out var requisition);

            if (!hasGlobalAccess)
            {
                if (departmentId is not Guid scopedDepartmentId
                    || requisition is null
                    || requisition.DepartmentId != scopedDepartmentId)
                {
                    continue;
                }
            }

            results.Add(new DeliverySearchResult(
                candidate.Id,
                candidate.DeliveryNumber,
                candidate.RequisitionId,
                requisition?.RequisitionNumber,
                candidate.Status.ToString(),
                hasGlobalAccess ? candidate.Remarks : null));

            if (results.Count >= limit)
            {
                break;
            }
        }

        return results;
    }
}
