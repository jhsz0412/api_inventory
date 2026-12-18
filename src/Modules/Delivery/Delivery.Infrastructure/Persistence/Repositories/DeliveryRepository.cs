
using Delivery.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using DeliveryEntity = Delivery.Domain.Entities.Delivery;

namespace Delivery.Infrastructure.Persistence.Repositories;

public sealed class DeliveryRepository : IDeliveryRepository
{
    private readonly DeliveryDbContext _context;

    public DeliveryRepository(DeliveryDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(
        DeliveryEntity delivery,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(delivery);

        await _context.Deliveries.AddAsync(
            delivery,
            cancellationToken);
    }

    public async Task<DeliveryEntity?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return await _context.Deliveries
            .AsNoTracking()
            .Include(x => x.Items)
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);
    }

    public async Task<DeliveryEntity?> GetByIdForDispatchAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (_context.Database.IsRelational())
        {
            // UPDLOCK makes a second dispatch of this delivery wait, and
            // HOLDLOCK keeps the lock until the surrounding transaction ends.
            // This is a query hint, so the schema stays unchanged.
            await _context.Deliveries
                .FromSql(
                    $"SELECT * FROM [Deliveries] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {id}")
                .AsNoTracking()
                .FirstOrDefaultAsync(cancellationToken);

            // Refresh the delivery and its items if this scope previously
            // wrote either of them before acquiring the lock.
            var tracked = _context.ChangeTracker
                .Entries<DeliveryEntity>()
                .FirstOrDefault(entry =>
                    entry.State != EntityState.Detached &&
                    entry.Entity.Id == id);

            if (tracked is not null)
            {
                foreach (var item in tracked.Entity.Items.ToArray())
                    _context.Entry(item).State = EntityState.Detached;

                tracked.State = EntityState.Detached;
            }
        }

        return await _context.Deliveries
            .Include(x => x.Items)
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);
    }

    public async Task<IReadOnlyList<DeliveryEntity>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await _context.Deliveries
            .AsNoTracking()
            .Include(x => x.Items)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task LockRequisitionAllocationsAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        if (!_context.Database.IsRelational())
            return;

        // There may be no delivery row to lock when the first request arrives.
        // Serialize allocations for this requisition until the transaction commits.
        var resource = $"DeliveryAllocations:{requisitionId:D}";
        await _context.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock
                @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction';
            IF @result < 0
                THROW 51000, 'Unable to lock allocations for the requisition.', 1;
            """, cancellationToken);
    }

    public async Task<IReadOnlyList<DeliveryEntity>> GetByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Deliveries
            .AsNoTracking()
            .Include(x => x.Items)
            .Where(x => x.RequisitionId == requisitionId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DeliveryEntity>> GetSummariesAsync(
        IReadOnlyCollection<Guid>? requisitionIds,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Deliveries.AsNoTracking();

        if (requisitionIds is not null)
        {
            if (requisitionIds.Count == 0)
                return [];

            query = query.Where(
                delivery => requisitionIds.Contains(delivery.RequisitionId));
        }

        return await query
            .OrderByDescending(delivery => delivery.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> DeliveryNumberExistsAsync(
        string deliveryNumber,
        CancellationToken cancellationToken = default)
    {
        return await _context.Deliveries
            .AnyAsync(
                x => x.DeliveryNumber == deliveryNumber,
                cancellationToken);
    }

    public Task<bool> IsInventoryItemReferencedAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        return _context.DeliveryItems
            .AsNoTracking()
            .AnyAsync(
                item => item.InventoryItemId == inventoryItemId,
                cancellationToken);
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }
}
