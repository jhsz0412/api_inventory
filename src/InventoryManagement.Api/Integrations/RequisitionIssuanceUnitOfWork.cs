using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Requisitions.Application.Contracts;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Runs the Requisitions save and the Inventory stock deduction inside one
/// SQL Server transaction. Both contexts are pointed at the same physical
/// connection before the transaction starts, which is what EF Core's
/// UseTransaction requires. No distributed transaction is involved.
/// </summary>
public sealed class RequisitionIssuanceUnitOfWork
    : IRequisitionIssuanceUnitOfWork
{
    private readonly RequisitionsDbContext _requisitionsDb;
    private readonly InventoryDbContext _inventoryDb;

    public RequisitionIssuanceUnitOfWork(
        RequisitionsDbContext requisitionsDb,
        InventoryDbContext inventoryDb)
    {
        _requisitionsDb = requisitionsDb;
        _inventoryDb = inventoryDb;
    }

    public bool IsInsideOuterTransaction =>
        _requisitionsDb.Database.IsRelational() &&
        _requisitionsDb.Database.CurrentTransaction is not null;

    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        // EF InMemory has no transactions and separate stores, so the unit
        // tests simply execute the operation. SQL Server always takes the
        // relational path below.
        if (!_requisitionsDb.Database.IsRelational())
            return await operation(cancellationToken);

        // A larger unit of work (fulfillment issuance) can already own one
        // shared transaction for Requisitions, Inventory, and Fulfillment.
        // In that case run inside it and let the owner commit or roll back.
        if (_requisitionsDb.Database.CurrentTransaction is not null)
        {
            if (_inventoryDb.Database.CurrentTransaction is null)
            {
                throw new InvalidOperationException(
                    "Requisitions already has a transaction, but Inventory does " +
                    "not share it.");
            }

            return await operation(cancellationToken);
        }

        await _requisitionsDb.Database.CloseConnectionAsync();
        await _inventoryDb.Database.CloseConnectionAsync();

        var requisitionsConnection =
            _requisitionsDb.GetService<IRelationalConnection>();

        var inventoryConnection =
            _inventoryDb.GetService<IRelationalConnection>();

        // Sharing a DbConnection only works when both module contexts target
        // the same database. Otherwise the stock deduction would silently be
        // written to a different database than the issuance document.
        if (!string.Equals(
                requisitionsConnection.ConnectionString,
                inventoryConnection.ConnectionString,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "The Requisitions and Inventory modules must use the same " +
                "database connection to issue warehouse stock atomically.");
        }

        // Both contexts must use the same DbConnection instance. The
        // Requisitions connection remains the owner and is disposed with its
        // scoped DbContext; the Inventory context does not take ownership.
        inventoryConnection.SetDbConnection(
            requisitionsConnection.DbConnection,
            contextOwnsConnection: false);

        await using var transaction =
            await _requisitionsDb.Database.BeginTransactionAsync(
                cancellationToken);

        var inventoryTransaction =
            await _inventoryDb.Database.UseTransactionAsync(
                transaction.GetDbTransaction(),
                cancellationToken);

        try
        {
            var result = await operation(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return result;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        finally
        {
            if (inventoryTransaction is not null)
                await inventoryTransaction.DisposeAsync();
        }
    }
}
