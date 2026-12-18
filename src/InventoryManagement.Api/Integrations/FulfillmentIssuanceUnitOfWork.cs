using Fulfillment.Application.Contracts;
using Fulfillment.Application.Exceptions;
using Fulfillment.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Requisitions.Infrastructure.Persistence;
using System.Data;
using System.Data.Common;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Runs the fulfillment update, the Requisitions issuance record, and the
/// Inventory stock deduction inside one SQL Server transaction. The
/// Requisitions connection is the owner; Inventory and Fulfillment use the
/// same physical connection and transaction, so one commit or rollback covers
/// all three modules.
/// </summary>
public sealed class FulfillmentIssuanceUnitOfWork
    : IFulfillmentIssuanceUnitOfWork
{
    private const int AppLockTimeoutMilliseconds = 15000;

    private readonly FulfillmentDbContext _fulfillmentDb;
    private readonly RequisitionsDbContext _requisitionsDb;
    private readonly InventoryDbContext _inventoryDb;

    public FulfillmentIssuanceUnitOfWork(
        FulfillmentDbContext fulfillmentDb,
        RequisitionsDbContext requisitionsDb,
        InventoryDbContext inventoryDb)
    {
        _fulfillmentDb = fulfillmentDb;
        _requisitionsDb = requisitionsDb;
        _inventoryDb = inventoryDb;
    }

    public async Task<T> ExecuteAsync<T>(
        Guid requisitionId,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        if (requisitionId == Guid.Empty)
            throw new ArgumentException(
                "Requisition ID is required to lock fulfillment issuance.",
                nameof(requisitionId));

        // EF InMemory has no transactions or application locks. Unit tests
        // execute the operation directly; SQL Server takes the path below.
        if (!_requisitionsDb.Database.IsRelational())
            return await operation(cancellationToken);

        await _fulfillmentDb.Database.CloseConnectionAsync();
        await _requisitionsDb.Database.CloseConnectionAsync();
        await _inventoryDb.Database.CloseConnectionAsync();

        var fulfillmentConnection =
            _fulfillmentDb.GetService<IRelationalConnection>();
        var requisitionsConnection =
            _requisitionsDb.GetService<IRelationalConnection>();
        var inventoryConnection =
            _inventoryDb.GetService<IRelationalConnection>();

        // All three contexts must target the same database. Otherwise a
        // fulfillment save could commit separately from stock deduction.
        var connectionString = requisitionsConnection.ConnectionString;

        if (!string.Equals(
                connectionString,
                fulfillmentConnection.ConnectionString,
                StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(
                connectionString,
                inventoryConnection.ConnectionString,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "The Fulfillment, Requisitions, and Inventory modules must " +
                "use the same database connection to issue stock atomically.");
        }

        fulfillmentConnection.SetDbConnection(
            requisitionsConnection.DbConnection,
            contextOwnsConnection: false);
        inventoryConnection.SetDbConnection(
            requisitionsConnection.DbConnection,
            contextOwnsConnection: false);

        await using var transaction =
            await _requisitionsDb.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

        var fulfillmentTransaction =
            await _fulfillmentDb.Database.UseTransactionAsync(
                transaction.GetDbTransaction(),
                cancellationToken);
        var inventoryTransaction =
            await _inventoryDb.Database.UseTransactionAsync(
                transaction.GetDbTransaction(),
                cancellationToken);

        try
        {
            await AcquireApplicationLockAsync(
                requisitionsConnection,
                transaction,
                $"requisition-issuance:{requisitionId:N}",
                cancellationToken);

            var result = await operation(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(CancellationToken.None);

            throw new FulfillmentConflictException(
                "Fulfillment or issuance data changed during processing. " +
                "Reload the record and retry the issuance.");
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            if (inventoryTransaction is not null)
                await inventoryTransaction.DisposeAsync();

            if (fulfillmentTransaction is not null)
                await fulfillmentTransaction.DisposeAsync();
        }
    }

    private static async Task AcquireApplicationLockAsync(
        IRelationalConnection connection,
        IDbContextTransaction transaction,
        string resource,
        CancellationToken cancellationToken)
    {
        var dbConnection = connection.DbConnection;

        if (dbConnection.State != ConnectionState.Open)
            await dbConnection.OpenAsync(cancellationToken);

        await using var command = dbConnection.CreateCommand();
        command.CommandText = "sp_getapplock";
        command.CommandType = CommandType.StoredProcedure;
        command.Transaction = transaction.GetDbTransaction();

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
        {
            throw new FulfillmentConflictException(
                "This requisition is currently being issued by another " +
                "request. Reload the record and retry the issuance.");
        }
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
