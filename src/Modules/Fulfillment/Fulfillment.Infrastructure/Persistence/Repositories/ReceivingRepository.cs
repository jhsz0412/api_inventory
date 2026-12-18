using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fulfillment.Infrastructure.Persistence.Repositories;

public sealed class ReceivingRepository(FulfillmentDbContext context) : IReceivingRepository
{
    public async Task<ReceivingLedger> GetAsync(IReadOnlyCollection<Guid> requisitionIds, CancellationToken token)
    {
        if (requisitionIds.Count == 0)
            return new ReceivingLedger([], [], []);

        var receipts = await context.Set<DeliveryReceipt>().Where(receipt => requisitionIds.Contains(receipt.RequisitionId))
            .Include(receipt => receipt.Lines).ToListAsync(token);
        var exceptions = await context.Set<DeliveryReceivingException>()
            .Where(exception => requisitionIds.Contains(exception.RequisitionId)).ToListAsync(token);
        var returns = await context.Set<DeliveryReceivingReturn>()
            .Where(returned => requisitionIds.Contains(returned.RequisitionId)).ToListAsync(token);
        return new ReceivingLedger(receipts, exceptions, returns);
    }

    public void Add(DeliveryReceipt receipt) => context.Add(receipt);
    public void Add(DeliveryReceivingException exception) => context.Add(exception);
    public void Add(DeliveryReceivingReturn returned) => context.Add(returned);
    public Task SaveChangesAsync(CancellationToken token) => context.SaveChangesAsync(token);
}
