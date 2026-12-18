using Delivery.Application.DTOs;

namespace Delivery.Application.Interfaces;

public interface IRequisitionDeliveryLookup
{
    Task<RequisitionDeliverySource?> GetRequisitionAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Batch variant used by search so department filtering and requisition
    /// number display do not issue one query per delivery. The default loops
    /// over the single lookup for existing implementations.
    /// </summary>
    async Task<IReadOnlyDictionary<Guid, RequisitionDeliverySource>> GetRequisitionsAsync(
        IReadOnlyCollection<Guid> requisitionIds,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<Guid, RequisitionDeliverySource>();

        foreach (var requisitionId in requisitionIds.Distinct())
        {
            var requisition = await GetRequisitionAsync(
                requisitionId,
                cancellationToken);

            if (requisition is not null)
            {
                result[requisitionId] = requisition;
            }
        }

        return result;
    }

    Task<IReadOnlyDictionary<Guid, RequisitionDeliverySource>> GetDispatchReferencesAsync(
        IReadOnlyCollection<Guid> requisitionIds, CancellationToken cancellationToken = default)
        => GetRequisitionsAsync(requisitionIds, cancellationToken);

    /// <summary>
    /// Finds requisitions whose number matches the search term so delivery
    /// search can also match the related requisition number.
    /// </summary>
    Task<IReadOnlyCollection<RequisitionDeliverySource>> SearchRequisitionsAsync(
        string query,
        int limit,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyCollection<RequisitionDeliverySource>>([]);
}
