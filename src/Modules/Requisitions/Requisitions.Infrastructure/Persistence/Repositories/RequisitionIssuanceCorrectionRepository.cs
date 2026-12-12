using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Entities;
using Requisitions.Infrastructure.Persistence;

namespace Requisitions.Infrastructure.Persistence.Repositories;

public sealed class RequisitionIssuanceCorrectionRepository
    : IRequisitionIssuanceCorrectionRepository
{
    private readonly RequisitionsDbContext _context;

    public RequisitionIssuanceCorrectionRepository(RequisitionsDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(
        RequisitionIssuanceCorrection correction,
        CancellationToken cancellationToken = default)
    {
        await _context.RequisitionIssuanceCorrections.AddAsync(
            correction,
            cancellationToken);
    }

    public Task<RequisitionIssuanceCorrection?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return _context.RequisitionIssuanceCorrections
            .Include(x => x.Items)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public Task<RequisitionIssuanceCorrection?> GetByRequestIdAsync(
        Guid requisitionId,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        return _context.RequisitionIssuanceCorrections
            .Include(x => x.Items)
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.RequisitionId == requisitionId &&
                     x.ClientRequestId == requestId,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<RequisitionIssuanceCorrection>> GetByIssuanceIdAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default)
    {
        return await _context.RequisitionIssuanceCorrections
            .Include(x => x.Items)
            .AsNoTracking()
            .Where(x => x.IssuanceDocumentId == issuanceId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<RequisitionIssuanceCorrectionItem>> GetItemsByIssuanceItemIdsAsync(
        IReadOnlyCollection<Guid> issuanceItemIds,
        CancellationToken cancellationToken = default)
    {
        return await _context.RequisitionIssuanceCorrectionItems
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
