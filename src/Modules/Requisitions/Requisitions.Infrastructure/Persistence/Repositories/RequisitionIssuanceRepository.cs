using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;
using System.Data;

namespace Requisitions.Infrastructure.Persistence.Repositories;

public sealed class RequisitionIssuanceRepository
    : IRequisitionIssuanceRepository
{
    private readonly RequisitionsDbContext _context;

    public RequisitionIssuanceRepository(RequisitionsDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(
        RequisitionIssuance issuance,
        CancellationToken cancellationToken = default)
    {
        await _context.RequisitionIssuances.AddAsync(
            issuance,
            cancellationToken);
    }

    public Task<RequisitionIssuance?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return _context.RequisitionIssuances
            .Include(x => x.Items)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyCollection<RequisitionIssuance>>
        GetByRequisitionIdAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default)
    {
        return await _context.RequisitionIssuances
            .Include(x => x.Items)
            .AsNoTracking()
            .Where(x => x.RequisitionId == requisitionId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> HasIssuedDocumentAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        return _context.RequisitionIssuances
            .AsNoTracking()
            .AnyAsync(
                x => x.RequisitionId == requisitionId &&
                     x.Status == RequisitionIssuanceStatus.Issued,
                cancellationToken);
    }

    public async Task<int> GetNextMonthlySequenceAsync(
        int year,
        int month,
        CancellationToken cancellationToken = default)
    {
        if (year < 1 || year > 9999)
            throw new ArgumentOutOfRangeException(nameof(year));

        if (month < 1 || month > 12)
            throw new ArgumentOutOfRangeException(nameof(month));

        // The unit tests use the in-memory provider, which cannot execute
        // SQL Server MERGE statements. Production always takes the relational
        // path, where the serializable transaction and the (Year, Month)
        // primary key make the allocation concurrency-safe.
        if (!_context.Database.IsRelational())
        {
            return await GetNextMonthlySequenceInMemoryAsync(
                year,
                month,
                cancellationToken);
        }

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

        await _context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            MERGE INTO dbo.RequisitionIssuanceNumberSequences WITH (HOLDLOCK) AS target
            USING (VALUES ({year}, {month})) AS source ([Year], [Month])
            ON target.[Year] = source.[Year]
               AND target.[Month] = source.[Month]
            WHEN MATCHED THEN
                UPDATE SET [LastNumber] = target.[LastNumber] + 1
            WHEN NOT MATCHED THEN
                INSERT ([Year], [Month], [LastNumber])
                VALUES (source.[Year], source.[Month], 1);
            """,
            cancellationToken);

        var nextNumber = await _context.RequisitionIssuanceNumberSequences
            .AsNoTracking()
            .Where(x => x.Year == year && x.Month == month)
            .Select(x => x.LastNumber)
            .SingleAsync(cancellationToken);

        if (nextNumber > RequisitionIssuanceNumberSequence.MaximumMonthlyNumber)
        {
            // Roll back so the sequence is not advanced further. Every retry
            // will stop here until the month is handled explicitly.
            await transaction.RollbackAsync(cancellationToken);

            throw new InvalidOperationException(
                $"The monthly issuance sequence for {year:D4}-{month:D2} " +
                $"has reached its maximum of " +
                $"{RequisitionIssuanceNumberSequence.MaximumMonthlyNumber}. " +
                "No further issuance numbers can be generated for this month.");
        }

        await transaction.CommitAsync(cancellationToken);

        return nextNumber;
    }

    private async Task<int> GetNextMonthlySequenceInMemoryAsync(
        int year,
        int month,
        CancellationToken cancellationToken)
    {
        var sequence = await _context.RequisitionIssuanceNumberSequences
            .FirstOrDefaultAsync(
                x => x.Year == year && x.Month == month,
                cancellationToken);

        if (sequence is null)
        {
            sequence = new RequisitionIssuanceNumberSequence(year, month);

            await _context.RequisitionIssuanceNumberSequences.AddAsync(
                sequence,
                cancellationToken);
        }

        var nextNumber = sequence.GetNextNumber();

        await _context.SaveChangesAsync(cancellationToken);

        return nextNumber;
    }
}
