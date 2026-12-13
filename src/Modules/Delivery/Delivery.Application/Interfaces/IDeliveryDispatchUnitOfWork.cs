namespace Delivery.Application.Interfaces;

/// <summary>
/// Runs the Inventory stock deduction and the Delivery status save inside one
/// database transaction. Implemented in the API host because it needs the
/// Delivery and Inventory DbContexts. Non-relational test providers simply
/// execute the operation without a shared transaction.
/// </summary>
public interface IDeliveryDispatchUnitOfWork
{
    Task<T> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default);
}
