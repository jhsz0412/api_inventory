using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;
using System.Data;
using System.Data.Common;

namespace Requisitions.Infrastructure.Persistence.Repositories;

public sealed class RequisitionIssuanceRepository
    : IRequisitionIssuanceRepository
{
    private const int AppLockTimeoutMilliseconds = 15000;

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

    public Task<RequisitionIssuance?> GetByRequestIdAsync(
        Guid requisitionId,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        return _context.RequisitionIssuances
            .Include(x => x.Items)
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.RequisitionId == requisitionId &&
                     x.ClientRequestId == requestId,
                cancellationToken);
    }

    public async Task AcquireIssuanceLockAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        if (requisitionId == Guid.Empty)
            throw new ArgumentException(
                "Requisition ID is required.",
                nameof(requisitionId));

        // The unit tests use EF InMemory, which cannot execute
        // sp_getapplock. Production and SQL Server integration runs take the
        // relational path below.
        if (!_context.Database.IsRelational())
            return;

        await AcquireApplicationLockAsync(
            $"requisition-issuance:{requisitionId:N}",
            cancellationToken);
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

        // An outer fulfillment issuance transaction may already be active on
        // this connection. Reserve the number inside that transaction instead
        // of opening a nested transaction that EF Core cannot support.
        var ownsTransaction =
            _context.Database.CurrentTransaction is null;

        IDbContextTransaction? transaction = ownsTransaction
            ? await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken)
            : null;

        try
        {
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
                if (transaction is not null)
                    await transaction.RollbackAsync(cancellationToken);

                throw new InvalidOperationException(
                    $"The monthly issuance sequence for {year:D4}-{month:D2} " +
                    $"has reached its maximum of " +
                    $"{RequisitionIssuanceNumberSequence.MaximumMonthlyNumber}. " +
                    "No further issuance numbers can be generated for this month.");
            }

            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);

            return nextNumber;
        }
        finally
        {
            if (transaction is not null)
                await transaction.DisposeAsync();
        }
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

    private async Task AcquireApplicationLockAsync(
        string resource,
        CancellationToken cancellationToken)
    {
        var connection = _context.Database.GetDbConnection();

        if (connection.State != ConnectionState.Open)
            await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = "sp_getapplock";
        command.CommandType = CommandType.StoredProcedure;
        command.Transaction = _context.Database.CurrentTransaction
            ?.GetDbTransaction();

        AddParameter(command, "@Resource", resource);
        AddParameter(command, "@LockMode", "Exclusive");
        AddParameter(command, "@LockOwner", "Transaction");
        AddParameter(command, "@LockTimeout", AppLockTimeoutMilliseconds);

        var returnValue = command.CreateParameter();
        returnValue.ParameterName = "@Result";
        returnValue.DbType = DbType.Int32;
        returnValue.Direction = ParameterDirection.ReturnValue;
        command.Parameters.Add(returnValue);

        await command.ExecuteNonQueryAsync(cancellationToken);

        var result = returnValue.Value is int value ? value : -999;

        if (result < 0)
            throw new InvalidOperationException(
                "This requisition is currently being issued by another " +
                "request. Please retry the issuance.");
    }

    private static void AddParameter(
        DbCommand command,
        string name,
        object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
