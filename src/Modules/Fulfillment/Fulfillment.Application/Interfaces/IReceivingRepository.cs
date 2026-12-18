using Fulfillment.Domain.Entities;

namespace Fulfillment.Application.Interfaces;

public interface IReceivingRepository
{
    Task<ReceivingLedger> GetAsync(
        IReadOnlyCollection<Guid> requisitionIds, CancellationToken cancellationToken);

    void Add(DeliveryReceipt receipt);
    void Add(DeliveryReceivingException exception);
    void Add(DeliveryReceivingReturn returned);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record ReceivingLedger(
    IReadOnlyList<DeliveryReceipt> Receipts,
    IReadOnlyList<DeliveryReceivingException> Exceptions,
    IReadOnlyList<DeliveryReceivingReturn> Returns);
