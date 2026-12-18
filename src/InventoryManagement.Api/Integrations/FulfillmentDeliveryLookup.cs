using Delivery.Application.Interfaces;
using Fulfillment.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Adapts the Delivery repository to the read-only delivery progress contract
/// used by the fulfillment dashboard. Dashboard queries run in the API host so
/// Fulfillment never reads Delivery's DbContext directly.
/// </summary>
public sealed class FulfillmentDeliveryLookup(
    IDeliveryRepository deliveryRepository)
    : IFulfillmentDeliveryLookup
{
    public async Task<IReadOnlyCollection<FulfillmentDeliveryProgress>>
        GetAllAsync(CancellationToken cancellationToken = default)
    {
        var deliveries = await deliveryRepository.GetSummariesAsync(
            null,
            cancellationToken);

        return deliveries.Select(Map).ToArray();
    }

    public async Task<IReadOnlyCollection<FulfillmentDeliveryProgress>>
        GetByRequisitionIdsAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default)
    {
        if (requisitionIds.Count == 0)
            return [];

        var deliveries = await deliveryRepository.GetSummariesAsync(
            requisitionIds,
            cancellationToken);

        return deliveries.Select(Map).ToArray();
    }

    private static FulfillmentDeliveryProgress Map(
        Delivery.Domain.Entities.Delivery delivery)
    {
        return new FulfillmentDeliveryProgress(
            delivery.Id,
            delivery.RequisitionId,
            delivery.DeliveryNumber,
            delivery.Status.ToString(),
            delivery.CreatedAtUtc,
            delivery.ReadyForDispatchAtUtc,
            delivery.DispatchedAtUtc);
    }
}
