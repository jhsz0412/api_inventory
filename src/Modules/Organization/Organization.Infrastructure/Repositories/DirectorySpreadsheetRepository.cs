using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Organization.Application.Contracts;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;

namespace Organization.Infrastructure.Repositories;

public sealed class DirectorySpreadsheetRepository<T>(OrganizationDbContext dbContext)
    : IDirectorySpreadsheetRepository<T>
    where T : class, IOrganizationDirectoryEntry
{
    public async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken) =>
        await dbContext.Set<T>().AsNoTracking().ToListAsync(cancellationToken);

    public async Task<TResult> ImportAsync<TResult>(
        Func<IReadOnlyList<T>, ICollection<T>, TResult> apply,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = dbContext.Database.IsRelational()
                ? await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable, cancellationToken)
                : null;

            var entries = await dbContext.Set<T>().ToListAsync(cancellationToken);
            var additions = new List<T>();
            var result = apply(entries, additions);

            dbContext.Set<T>().AddRange(additions);
            if (dbContext.ChangeTracker.HasChanges())
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return result;
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new DirectoryImportConflictException(exception);
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqlException { Number: 1205 or 2601 or 2627 })
        {
            throw new DirectoryImportConflictException(exception);
        }
        catch (SqlException exception) when (exception.Number == 1205)
        {
            throw new DirectoryImportConflictException(exception);
        }
    }
}
