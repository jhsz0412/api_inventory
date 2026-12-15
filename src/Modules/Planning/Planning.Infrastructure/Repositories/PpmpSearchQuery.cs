using Microsoft.EntityFrameworkCore;
using Planning.Application.Search;
using Planning.Infrastructure.Persistence;

namespace Planning.Infrastructure.Repositories;

public sealed class PpmpSearchQuery(
    PlanningDbContext context) : IPpmpSearchQuery
{
    public async Task<IReadOnlyList<PpmpSearchResult>> SearchAsync(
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

        var source = context.Ppmps.AsNoTracking().AsQueryable();

        if (!hasGlobalAccess)
        {
            if (departmentId is not Guid scopedDepartmentId)
            {
                return [];
            }

            source = source.Where(x => x.DepartmentId == scopedDepartmentId);
        }

        var rows = await source
            .Where(x => x.Code.ToLower().Contains(term)
                        || (x.Description != null
                            && x.Description.ToLower().Contains(term)))
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(limit)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Description,
                x.Status
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new PpmpSearchResult(
                row.Id,
                row.Code,
                row.Description,
                row.Status.ToString()))
            .ToList();
    }
}
