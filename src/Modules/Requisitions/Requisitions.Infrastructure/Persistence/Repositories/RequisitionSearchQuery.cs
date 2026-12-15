using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Search;

namespace Requisitions.Infrastructure.Persistence.Repositories;

public sealed class RequisitionSearchQuery(
    RequisitionsDbContext context) : IRequisitionSearchQuery
{
    public async Task<IReadOnlyList<RequisitionSearchResult>> SearchAsync(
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

        var source = context.Requisitions.AsNoTracking().AsQueryable();

        if (!hasGlobalAccess)
        {
            if (departmentId is not Guid scopedDepartmentId)
            {
                return [];
            }

            source = source.Where(x => x.DepartmentId == scopedDepartmentId);
        }

        var rows = await source
            .Where(x => x.RequisitionNumber.ToLower().Contains(term)
                        || x.Purpose.ToLower().Contains(term))
            .OrderByDescending(x => x.RequestedAtUtc)
            .Take(limit)
            .Select(x => new
            {
                x.Id,
                x.RequisitionNumber,
                x.Purpose,
                x.Status,
                x.DepartmentId
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new RequisitionSearchResult(
                row.Id,
                row.RequisitionNumber,
                row.Purpose,
                row.Status.ToString(),
                row.DepartmentId))
            .ToList();
    }

    public async Task<IReadOnlyDictionary<Guid, RequisitionReference>> GetReferencesAsync(
        IReadOnlyCollection<Guid> requisitionIds,
        CancellationToken cancellationToken = default)
    {
        if (requisitionIds.Count == 0)
        {
            return new Dictionary<Guid, RequisitionReference>();
        }

        var rows = await context.Requisitions
            .AsNoTracking()
            .Where(x => requisitionIds.Contains(x.Id))
            .Select(x => new
            {
                x.Id,
                x.RequisitionNumber,
                x.Status,
                x.DepartmentId
            })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            row => row.Id,
            row => new RequisitionReference(
                row.Id,
                row.RequisitionNumber,
                row.Status.ToString(),
                row.DepartmentId));
    }
}
