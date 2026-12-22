using System.Data;
using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Domain.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Inventory.Infrastructure.Persistence.Repositories;

internal sealed class InventorySpreadsheetData(InventoryDbContext context) : IInventorySpreadsheetData
{
    public async Task<IReadOnlyList<InventoryLocationStockBalance>> GetLocationBalancesAsync(
        CancellationToken cancellationToken) =>
        await context.Set<InventoryLocationStockBalance>().AsNoTracking().ToListAsync(cancellationToken);

    public async Task<InventorySpreadsheetImportResult> ImportInTransactionAsync(
        Func<Task<InventorySpreadsheetImportResult>> import,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            var result = await import();
            if (result.Errors.Count == 0)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return result;
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new InventorySpreadsheetConflictException(exception);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException { Number: 1205 or 2601 or 2627 })
        {
            throw new InventorySpreadsheetConflictException(exception);
        }
        catch (SqlException exception) when (exception.Number == 1205)
        {
            throw new InventorySpreadsheetConflictException(exception);
        }
    }
}
