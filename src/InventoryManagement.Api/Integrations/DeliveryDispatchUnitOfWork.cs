using Delivery.Application.Interfaces;
using Delivery.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Runs the Inventory stock deduction and the Delivery status save inside one
/// SQL Server transaction. Both contexts are pointed at the same physical
/// connection before the transaction starts, which is what EF Core's
/// UseTransaction requires. No distributed transaction is involved.
/// </summary>
public sealed class DeliveryDispatchUnitOfWork
    : IDeliveryDispatchUnitOfWork
{
    private readonly DeliveryDbContext _deliveryDb;
    private readonly InventoryDbContext _inventoryDb;

    public DeliveryDispatchUnitOfWork(
        DeliveryDbContext deliveryDb,
        InventoryDbContext inventoryDb)
    {
        _deliveryDb = deliveryDb;
        _inventoryDb = inventoryDb;
    }

    public async Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        // EF InMemory has no transactions and separate stores, so the unit
        // tests simply execute the operation. SQL Server always takes the
        // relational path below.
        if (!_deliveryDb.Database.IsRelational())
            return await operation(cancellationToken);

        await _deliveryDb.Database.CloseConnectionAsync();
        await _inventoryDb.Database.CloseConnectionAsync();

        var deliveryConnection =
            _deliveryDb.GetService<IRelationalConnection>();

        var inventoryConnection =
            _inventoryDb.GetService<IRelationalConnection>();

        // Sharing a DbConnection only works when both module contexts target
        // the same database. Otherwise the stock deduction would silently be
        // written to a different database than the delivery status.
        if (!string.Equals(
                deliveryConnection.ConnectionString,
                inventoryConnection.ConnectionString,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "The Delivery and Inventory modules must use the same " +
                "database connection to dispatch a delivery atomically.");
        }

        // Both contexts must use the same DbConnection instance. The
        // Delivery connection remains the owner and is disposed with its
        // scoped DbContext; the Inventory context does not take ownership.
        inventoryConnection.SetDbConnection(
            deliveryConnection.DbConnection,
            contextOwnsConnection: false);

        await using var transaction =
            await _deliveryDb.Database.BeginTransactionAsync(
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
