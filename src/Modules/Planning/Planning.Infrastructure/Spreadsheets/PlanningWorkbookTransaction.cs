using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Planning.Application.Contracts;
using Planning.Infrastructure.Persistence;

namespace Planning.Infrastructure.Spreadsheets;

internal sealed class PlanningWorkbookTransaction(PlanningDbContext context) : IPlanningWorkbookTransaction
{
    public async Task<PlanningImportResult> ImportAsync(
        Func<Task<PlanningImportResult>> import, CancellationToken cancellationToken)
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
            throw new PlanningWorkbookConflictException(exception);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException { Number: 1205 or 2601 or 2627 })
        {
            throw new PlanningWorkbookConflictException(exception);
        }
        catch (SqlException exception) when (exception.Number == 1205)
        {
            throw new PlanningWorkbookConflictException(exception);
        }
    }
}
