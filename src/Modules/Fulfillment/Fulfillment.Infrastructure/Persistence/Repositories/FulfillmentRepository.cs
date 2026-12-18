using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fulfillment.Infrastructure.Persistence.Repositories;

public sealed class FulfillmentRepository(FulfillmentDbContext dbContext)
    : IFulfillmentRepository
{
    public async Task AddAsync(
        FulfillmentRecord record,
        CancellationToken cancellationToken = default)
    {
        await dbContext.FulfillmentRecords.AddAsync(record, cancellationToken);
    }

    public async Task<FulfillmentRecord?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return await LoadGraph(dbContext.FulfillmentRecords)
            .FirstOrDefaultAsync(record => record.Id == id, cancellationToken);
    }

    public Task<Guid?> GetRequisitionIdByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return dbContext.FulfillmentRecords
            .AsNoTracking()
            .Where(record => record.Id == id)
            .Select(record => (Guid?)record.RequisitionId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<FulfillmentRecord?> ReloadByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        dbContext.ChangeTracker.Clear();
        return await GetByIdAsync(id, cancellationToken);
    }

    public async Task<FulfillmentRecord?> GetByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        return await LoadGraph(dbContext.FulfillmentRecords)
            .FirstOrDefaultAsync(
                record => record.RequisitionId == requisitionId,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<FulfillmentRecord>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await LoadGraph(dbContext.FulfillmentRecords)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<FulfillmentRecord>>
        GetByRequisitionIdsAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default)
    {
        if (requisitionIds.Count == 0)
            return [];

        return await LoadGraph(dbContext.FulfillmentRecords)
            .AsNoTracking()
            .Where(record => requisitionIds.Contains(record.RequisitionId))
            .ToListAsync(cancellationToken);
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static IQueryable<FulfillmentRecord> LoadGraph(
        IQueryable<FulfillmentRecord> query)
    {
        return query
            .Include(record => record.Items)
            .Include(record => record.Events)
            .Include(record => record.PickingRecords)
            .Include(record => record.Packages)
                .ThenInclude(package => package.Items);
    }
}
