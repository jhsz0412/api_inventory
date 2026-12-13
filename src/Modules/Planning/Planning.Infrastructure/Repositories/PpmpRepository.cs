using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Planning.Application.Contracts;
using Planning.Domain.Entities;
using Planning.Domain.Enums;
using Planning.Infrastructure.Persistence;

namespace Planning.Infrastructure.Repositories;

public sealed class PpmpRepository(
    PlanningDbContext dbContext) : IPpmpRepository
{
    public async Task<IReadOnlyList<Ppmp>> GetAllAsync(
        PpmpFilter filter,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Ppmps
            .Include(x => x.Items)
            .Include(x => x.ApprovalHistory)
            .AsNoTracking()
            .AsQueryable();

        if (filter.FiscalYearId.HasValue)
            query = query.Where(x => x.FiscalYearId == filter.FiscalYearId.Value);

        if (filter.DepartmentId.HasValue)
            query = query.Where(x => x.DepartmentId == filter.DepartmentId.Value);

        if (!string.IsNullOrWhiteSpace(filter.Status) &&
            Enum.TryParse<PpmpStatus>(filter.Status, out var status))
        {
            query = query.Where(x => x.Status == status);
        }

        return await query
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<Ppmp?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Ppmps
            .Include(x => x.Items)
            .Include(x => x.ApprovalHistory)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<Ppmp?> GetByIdInDepartmentAsync(
        Guid id,
        Guid departmentId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Ppmps
            .Include(x => x.Items)
            .Include(x => x.ApprovalHistory)
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x =>
                    x.Id == id &&
                    x.DepartmentId == departmentId,
                cancellationToken);
    }

    public async Task<Ppmp?> GetByIdInDepartmentForUpdateAsync(
        Guid id,
        Guid departmentId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Ppmps
            .Include(x => x.Items)
            .Include(x => x.ApprovalHistory)
            .FirstOrDefaultAsync(
                x =>
                    x.Id == id &&
                    x.DepartmentId == departmentId,
                cancellationToken);
    }

    public async Task<PpmpItem?> GetItemByIdAsync(
        Guid ppmpItemId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.PpmpItems
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == ppmpItemId, cancellationToken);
    }

    public Task<bool> ExistsForDepartmentAsync(
        Guid fiscalYearId,
        Guid departmentId,
        Guid? excludeId = null,
        CancellationToken cancellationToken = default)
    {
        return dbContext.Ppmps.AnyAsync(
            x => x.FiscalYearId == fiscalYearId &&
                 x.DepartmentId == departmentId &&
                 (!excludeId.HasValue || x.Id != excludeId.Value),
            cancellationToken);
    }

    public Task<bool> ExistsByCodeAsync(
        Guid fiscalYearId,
        string code,
        Guid? excludeId = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = code.Trim().ToUpperInvariant();

        return dbContext.Ppmps.AnyAsync(
            x => x.FiscalYearId == fiscalYearId &&
                 x.Code == normalizedCode &&
                 (!excludeId.HasValue || x.Id != excludeId.Value),
            cancellationToken);
    }

    public Task<bool> IsInventoryItemReferencedAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        return dbContext.PpmpItems
            .AsNoTracking()
            .AnyAsync(
                item => item.InventoryItemId == inventoryItemId,
                cancellationToken);
    }

    public async Task AddAsync(
        Ppmp ppmp,
        CancellationToken cancellationToken = default)
    {
        await dbContext.Ppmps.AddAsync(ppmp, cancellationToken);
    }

    public async Task AddItemAsync(
        PpmpItem item,
        CancellationToken cancellationToken = default)
    {
        await dbContext.PpmpItems.AddAsync(item, cancellationToken);
    }

    public async Task AddHistoryAsync(
        PpmpApprovalHistory history,
        CancellationToken cancellationToken = default)
    {
        await dbContext.PpmpApprovalHistories.AddAsync(
            history,
            cancellationToken);
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new InvalidOperationException(
                "The PPMP was changed by another request. Refresh it and try again.",
                exception);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException sqlException &&
                  (sqlException.Number == 2601 || sqlException.Number == 2627))
        {
            throw new InvalidOperationException(
                "The PPMP data conflicts with an existing record. " +
                "A department may only have one PPMP per fiscal year, " +
                "and the reference number must be unique within that year.",
                exception);
        }
    }
}
