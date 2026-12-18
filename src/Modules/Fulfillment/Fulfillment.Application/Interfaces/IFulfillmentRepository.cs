using Fulfillment.Domain.Entities;

namespace Fulfillment.Application.Interfaces;

public interface IFulfillmentRepository
{
    Task AddAsync(
        FulfillmentRecord record,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads a record with its items and events. The returned entity is
    /// tracked for updates.
    /// </summary>
    Task<FulfillmentRecord?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Guid?> GetRequisitionIdByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Clears tracked changes and loads the record again from the database.
    /// Used after a concurrency conflict to read the committed state.
    /// </summary>
    Task<FulfillmentRecord?> ReloadByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<FulfillmentRecord?> GetByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<FulfillmentRecord>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<FulfillmentRecord>> GetByRequisitionIdsAsync(
        IReadOnlyCollection<Guid> requisitionIds,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);
}
