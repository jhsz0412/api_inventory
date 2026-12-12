namespace Requisitions.Application.Contracts;

/// <summary>
/// Runs the issuance document save and the Inventory stock deduction inside one
/// SQL Server transaction. Implemented in the API host because it needs the
/// Requisitions and Inventory DbContexts. Non-relational test providers simply
/// execute the operation without a shared transaction.
/// </summary>
public interface IRequisitionIssuanceUnitOfWork
{
    Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default);
}
