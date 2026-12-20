using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;
using System.Data;
using System.Data.Common;

namespace Requisitions.Infrastructure.Persistence.Repositories;

public sealed class RequisitionRepository : IRequisitionRepository
{
    private const int AppLockTimeoutMilliseconds = 15000;

    private readonly RequisitionsDbContext _context;

    public RequisitionRepository(RequisitionsDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(
        Requisition requisition,
        CancellationToken cancellationToken = default)
    {
        await _context.Requisitions.AddAsync(
            requisition,
            cancellationToken);
    }

    public async Task AddItemAsync(
    RequisitionItem item,
    CancellationToken cancellationToken = default)
    {
        await _context.RequisitionItems.AddAsync(
            item,
            cancellationToken);
    }

    public async Task<Requisition?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        return await _context.Requisitions
            .Include(x => x.Items)
            .FirstOrDefaultAsync(
                x => x.Id == id,
                cancellationToken);
    }

    public async Task<Requisition?> GetByIdInDepartmentAsync(
        Guid id,
        Guid departmentId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Requisitions
            .Include(x => x.Items)
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == id && x.DepartmentId == departmentId,
                cancellationToken);
    }

    public async Task<Requisition?> GetByIdInDepartmentForUpdateAsync(
        Guid id,
        Guid departmentId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Requisitions
            .Include(x => x.Items)
            .FirstOrDefaultAsync(
                x => x.Id == id && x.DepartmentId == departmentId,
                cancellationToken);
    }

    public async Task<IReadOnlyCollection<Requisition>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        return await _context.Requisitions
            .Include(x => x.Items)
            .AsNoTracking()
            .OrderByDescending(x => x.RequestedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<Requisition>> GetAllInDepartmentAsync(
        Guid departmentId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Requisitions
            .Include(x => x.Items)
            .AsNoTracking()
            .Where(x => x.DepartmentId == departmentId)
            .OrderByDescending(x => x.RequestedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> IsInventoryItemOnOpenRequisitionAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        return (
            from item in _context.RequisitionItems.AsNoTracking()
            join requisition in _context.Requisitions.AsNoTracking()
                on item.RequisitionId equals requisition.Id
            where item.InventoryItemId == inventoryItemId
                  && requisition.Status != RequisitionStatus.Fulfilled
                  && requisition.Status != RequisitionStatus.Rejected
                  && requisition.Status != RequisitionStatus.Cancelled
            select item.Id)
            .AnyAsync(cancellationToken);
    }

    public Task<bool> IsInventoryItemReferencedAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        return _context.RequisitionItems
            .AsNoTracking()
            .AnyAsync(
                item => item.InventoryItemId == inventoryItemId,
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

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"""
            MERGE INTO dbo.RequisitionNumberSequences WITH (HOLDLOCK) AS target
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

            var nextNumber = await _context.RequisitionNumberSequences
                .AsNoTracking()
                .Where(x => x.Year == year && x.Month == month)
                .Select(x => x.LastNumber)
                .SingleAsync(cancellationToken);

            if (nextNumber > RequisitionNumberSequence.MaximumMonthlyNumber)
            {
                // Roll back so the sequence is not advanced further. Every
                // retry will stop here until the month is handled explicitly.
                await transaction.RollbackAsync(cancellationToken);

                throw new InvalidOperationException(
                    $"The monthly RIS sequence for {year:D4}-{month:D2} has " +
                    $"reached its maximum of " +
                    $"{RequisitionNumberSequence.MaximumMonthlyNumber}. " +
                    "No further RIS numbers can be generated for this month.");
            }

            await transaction.CommitAsync(cancellationToken);

            return nextNumber;
        }

    private async Task<int> GetNextMonthlySequenceInMemoryAsync(
        int year,
        int month,
        CancellationToken cancellationToken)
    {
        var sequence = await _context.RequisitionNumberSequences
            .FirstOrDefaultAsync(
                x => x.Year == year && x.Month == month,
                cancellationToken);

        if (sequence is null)
        {
            sequence = new RequisitionNumberSequence(year, month);

            await _context.RequisitionNumberSequences.AddAsync(
                sequence,
                cancellationToken);
        }

        var nextNumber = sequence.GetNextNumber();

        await _context.SaveChangesAsync(cancellationToken);

        return nextNumber;
    }

    public async Task<IReadOnlyCollection<RequisitionPpmpUsage>> GetPpmpItemUsageAsync(
        IReadOnlyCollection<Guid> ppmpItemIds,
        CancellationToken cancellationToken = default)
    {
        if (ppmpItemIds.Count == 0)
            return [];

        var ids = ppmpItemIds.Distinct().ToArray();

        var rows = await (
            from item in _context.RequisitionItems.AsNoTracking()
            join requisition in _context.Requisitions.AsNoTracking()
                on item.RequisitionId equals requisition.Id
            where ids.Contains(item.PPMPItemId)
                  && (requisition.Status == RequisitionStatus.Submitted
                      || requisition.Status == RequisitionStatus.Approved
                      || requisition.Status == RequisitionStatus.FulfillmentInProgress
                      || requisition.Status == RequisitionStatus.Fulfilled)
            select new
            {
                item.PPMPItemId,
                item.QuantityRequested,
                item.FulfilledQuantity,
                item.EstimatedUnitCost,
                requisition.Status
            })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(row => row.PPMPItemId)
            .Select(group =>
            {
                decimal reservedQuantity = 0m;
                decimal fulfilledQuantity = 0m;
                decimal reservedBudget = 0m;
                decimal fulfilledBudget = 0m;

                foreach (var row in group)
                {
                    var fulfilled = row.Status == RequisitionStatus.Fulfilled
                        ? (row.FulfilledQuantity > 0m
                            ? row.FulfilledQuantity
                            : row.QuantityRequested)
                        : row.FulfilledQuantity;

                    var outstanding = Math.Max(
                        0m, row.QuantityRequested - fulfilled);

                    fulfilledQuantity += fulfilled;
                    fulfilledBudget += fulfilled * row.EstimatedUnitCost;

                    if (row.Status != RequisitionStatus.Fulfilled)
                    {
                        reservedQuantity += outstanding;
                        reservedBudget += outstanding * row.EstimatedUnitCost;
                    }
                }

                return new RequisitionPpmpUsage(
                    group.Key,
                    reservedQuantity,
                    fulfilledQuantity,
                    reservedBudget,
                    fulfilledBudget);
            })
            .ToArray();
    }

    public async Task<T> ExecuteWithPpmpAllocationLocksAsync<T>(
        IReadOnlyCollection<Guid> ppmpItemIds,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var ids = ppmpItemIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .OrderBy(id => id)
            .ToArray();

        if (ids.Length == 0)
            return await operation(cancellationToken);

        var existingTransaction = _context.Database.CurrentTransaction;
        await using var transaction = existingTransaction is null
            ? await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
            : null;

        try
        {
            foreach (var ppmpItemId in ids)
            {
                await AcquireApplicationLockAsync(
                    $"ppmp-item:{ppmpItemId:N}",
                    cancellationToken);
            }

            var result = await operation(cancellationToken);

            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);

            return result;
        }
        catch
        {
            if (transaction is not null)
                await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new InvalidOperationException(
                "This requisition was changed by another request. " +
                "Please refresh the requisition and try again.",
                exception);
        }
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
                "The PPMP allocation is busy. Please retry the request.");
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
