using System.Data;
using BuildingBlocks.Application.Spreadsheets;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.Api.Integrations.SettingsSpreadsheets;

internal sealed class SettingsImportTransaction<TService, TContext>(TContext context)
    : ISettingsImportTransaction<TService> where TContext : DbContext
{
    public async Task<SettingsImportResult> ImportAsync(
        Func<Task<SettingsImportResult>> import, CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);
            var result = await import();
            if (result.Errors.Count == 0)
                await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new SettingsWorkbookConflictException(exception);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException { Number: 1205 or 2601 or 2627 })
        {
            throw new SettingsWorkbookConflictException(exception);
        }
        catch (SqlException exception) when (exception.Number == 1205)
        {
            throw new SettingsWorkbookConflictException(exception);
        }
    }
}
