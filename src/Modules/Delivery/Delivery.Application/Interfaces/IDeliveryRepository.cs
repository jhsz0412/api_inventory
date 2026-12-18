
using DeliveryEntity = Delivery.Domain.Entities.Delivery;

namespace Delivery.Application.Interfaces;

public interface IDeliveryRepository
{
    Task AddAsync(
        DeliveryEntity delivery,
        CancellationToken cancellationToken = default);

    Task<DeliveryEntity?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads a delivery for dispatching. On a relational provider the
    /// delivery row is locked for the current transaction, so a concurrent
    /// dispatch of the same delivery waits until this transaction ends.
    /// </summary>
    Task<DeliveryEntity?> GetByIdForDispatchAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DeliveryEntity>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task LockRequisitionAllocationsAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DeliveryEntity>> GetByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lightweight delivery rows without items for dashboard aggregation.
    /// When <paramref name="requisitionIds"/> is null, returns all deliveries;
    /// otherwise returns only deliveries for the supplied requisitions.
    /// </summary>
    Task<IReadOnlyList<DeliveryEntity>> GetSummariesAsync(
        IReadOnlyCollection<Guid>? requisitionIds,
        CancellationToken cancellationToken = default);

    Task<bool> DeliveryNumberExistsAsync(
        string deliveryNumber,
        CancellationToken cancellationToken = default);

    Task<bool> IsInventoryItemReferencedAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default);

    Task SaveChangesAsync(
        CancellationToken cancellationToken = default);
}
