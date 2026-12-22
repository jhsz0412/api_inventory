using Organization.Domain.Entities;

namespace Organization.Application.Contracts;

public interface IDirectorySpreadsheetRepository<T>
    where T : class, IOrganizationDirectoryEntry
{
    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken);

    Task<TResult> ImportAsync<TResult>(
        Func<IReadOnlyList<T>, ICollection<T>, TResult> apply,
        CancellationToken cancellationToken);
}

public sealed class DirectoryImportConflictException(Exception innerException)
    : Exception(
        "The import conflicts with existing data or a concurrent change. " +
        "Refresh the list and check the workbook before retrying.",
        innerException);
