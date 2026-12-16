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
        return await dbContext.FulfillmentRecords
            .Include(record => record.Items)
            .Include(record => record.Events)
            .FirstOrDefaultAsync(record => record.Id == id, cancellationToken);
    }

    public async Task<FulfillmentRecord?> GetByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.FulfillmentRecords
            .Include(record => record.Items)
            .Include(record => record.Events)
            .FirstOrDefaultAsync(
                record => record.RequisitionId == requisitionId,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<FulfillmentRecord>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await dbContext.FulfillmentRecords
            .Include(record => record.Items)
            .Include(record => record.Events)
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

        return await dbContext.FulfillmentRecords
            .Include(record => record.Items)
            .Include(record => record.Events)
            .AsNoTracking()
            .Where(record => requisitionIds.Contains(record.RequisitionId))
            .ToListAsync(cancellationToken);
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
