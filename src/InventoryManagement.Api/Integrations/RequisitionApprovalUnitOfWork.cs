using System.Data;
using Approvals.Application.Exceptions;
using Approvals.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.Api.Integrations;

public sealed class RequisitionApprovalUnitOfWork(
    RequisitionsDbContext requisitions,
    ApprovalsDbContext approvals)
{
    public async Task<T> ExecuteAsync<T>(
        Guid requisitionId,
        Func<Task<T>> operation,
        CancellationToken cancellationToken)
    {
        if (!requisitions.Database.IsRelational())
            return await operation();

        if (!string.Equals(requisitions.Database.GetConnectionString(),
                approvals.Database.GetConnectionString(), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Requisitions and Approvals must use the same database.");
        }

        approvals.Database.SetDbConnection(requisitions.Database.GetDbConnection());
        await using var transaction = await requisitions.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        await using var enlisted = await approvals.Database.UseTransactionAsync(
            transaction.GetDbTransaction(), cancellationToken);

        var resource = $"requisition-approval:{requisitionId:N}";
        try
        {
            await requisitions.Database.ExecuteSqlInterpolatedAsync($"""
                DECLARE @result int;
                EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction', @LockTimeout = 15000;
                IF @result < 0 THROW 50001, 'Could not acquire the requisition approval lock.', 1;
                """, cancellationToken);
        }
        catch (SqlException exception) when (exception.Number == 50001)
        {
            throw new ApprovalConflictException(
                "The requisition is being updated. Retry the operation.", exception);
        }

        var result = await operation();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
