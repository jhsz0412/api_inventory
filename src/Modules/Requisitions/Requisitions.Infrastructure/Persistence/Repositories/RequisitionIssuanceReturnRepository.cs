using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Entities;
using Requisitions.Infrastructure.Persistence;

namespace Requisitions.Infrastructure.Persistence.Repositories;

public sealed class RequisitionIssuanceReturnRepository
    : IRequisitionIssuanceReturnRepository
{
    private readonly RequisitionsDbContext _context;

    public RequisitionIssuanceReturnRepository(RequisitionsDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(
        RequisitionIssuanceReturn returnDocument,
        CancellationToken cancellationToken = default)
    {
        await _context.RequisitionIssuanceReturns.AddAsync(
            returnDocument,
            cancellationToken);
    }

    public Task<RequisitionIssuanceReturn?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return _context.RequisitionIssuanceReturns
            .Include(x => x.Items)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public Task<RequisitionIssuanceReturn?> GetByRequestIdAsync(
        Guid requisitionId,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        return _context.RequisitionIssuanceReturns
            .Include(x => x.Items)
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.RequisitionId == requisitionId &&
                     x.ClientRequestId == requestId,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<RequisitionIssuanceReturn>> GetByIssuanceIdAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default)
    {
        return await _context.RequisitionIssuanceReturns
            .Include(x => x.Items)
            .AsNoTracking()
            .Where(x => x.IssuanceDocumentId == issuanceId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<RequisitionIssuanceReturnItem>> GetItemsByIssuanceItemIdsAsync(
        IReadOnlyCollection<Guid> issuanceItemIds,
        CancellationToken cancellationToken = default)
    {
        return await _context.RequisitionIssuanceReturnItems
            .AsNoTracking()
            .Where(x => issuanceItemIds.Contains(x.IssuanceItemId))
            .ToListAsync(cancellationToken);
    }

    public Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        return _context.SaveChangesAsync(cancellationToken);
    }
}
