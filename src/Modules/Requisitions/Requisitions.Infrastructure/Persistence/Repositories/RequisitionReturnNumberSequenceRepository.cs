using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Interfaces;
using System.Data;
using Requisitions.Domain.Entities;
using Requisitions.Infrastructure.Persistence;

namespace Requisitions.Infrastructure.Persistence.Repositories;

public sealed class RequisitionReturnNumberSequenceRepository
    : IRequisitionReturnNumberSequenceRepository
{
    private readonly RequisitionsDbContext _context;

    public RequisitionReturnNumberSequenceRepository(RequisitionsDbContext context)
    {
        _context = context;
    }

    public async Task<int> GetNextMonthlySequenceAsync(
        int year,
        int month,
        CancellationToken cancellationToken = default)
    {
        if (year < 1 || year > 9999)
        {
            throw new ArgumentOutOfRangeException(nameof(year));
        }

        if (month < 1 || month > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(month));
        }

        // The unit tests use the in-memory provider, which cannot execute
        // SQL Server MERGE statements. Production always takes the
        // relational path, where the serializable transaction and the
        // (Year, Month) primary key make the allocation concurrency-safe.
        if (!_context.Database.IsRelational())
        {
            return await GetNextMonthlySequenceInMemoryAsync(
                year,
                month,
                cancellationToken);
        }

        if (_context.Database.CurrentTransaction is not null)
            return await AllocateInTransactionAsync(year, month, cancellationToken);

        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

        var nextNumber = await AllocateInTransactionAsync(year, month, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return nextNumber;
    }

    private async Task<int> AllocateInTransactionAsync(int year, int month, CancellationToken cancellationToken)
    {
        await _context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            MERGE INTO dbo.RequisitionReturnNumberSequences WITH (HOLDLOCK) AS target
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

        var nextNumber = await _context.RequisitionReturnNumberSequences
            .AsNoTracking()
            .Where(x => x.Year == year && x.Month == month)
            .Select(x => x.LastNumber)
            .SingleAsync(cancellationToken);

        if (nextNumber > RequisitionReturnNumberSequence.MaximumMonthlyNumber)
        {
            // Roll back so the sequence is not advanced further. Every
            // retry will stop here until the month is handled explicitly.
            throw new InvalidOperationException(
                $"The monthly return sequence for {year:D4}-{month:D2} " +
                $"has reached its maximum of " +
                $"{RequisitionReturnNumberSequence.MaximumMonthlyNumber}. " +
                "No further return numbers can be generated for this month.");
        }

        return nextNumber;
    }

    private async Task<int> GetNextMonthlySequenceInMemoryAsync(
        int year,
        int month,
        CancellationToken cancellationToken)
    {
        var sequence = await _context.RequisitionReturnNumberSequences
            .FirstOrDefaultAsync(
                x => x.Year == year && x.Month == month,
                cancellationToken);

        if (sequence is null)
        {
            sequence = new RequisitionReturnNumberSequence(year, month);

            await _context.RequisitionReturnNumberSequences.AddAsync(
                sequence,
                cancellationToken);
        }

        var nextNumber = sequence.GetNextNumber();

        await _context.SaveChangesAsync(cancellationToken);

        return nextNumber;
    }
}
