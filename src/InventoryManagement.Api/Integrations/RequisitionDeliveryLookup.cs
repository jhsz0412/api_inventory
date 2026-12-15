using Delivery.Application.DTOs;
using Delivery.Application.Interfaces;
using Requisitions.Application.Interfaces;
using Requisitions.Application.Search;

namespace InventoryManagement.Api.Integrations;

public sealed class RequisitionDeliveryLookup : IRequisitionDeliveryLookup
{
    private readonly IRequisitionService _requisitionService;
    private readonly IRequisitionSearchQuery _requisitionSearchQuery;

    public RequisitionDeliveryLookup(
        IRequisitionService requisitionService,
        IRequisitionSearchQuery requisitionSearchQuery)
    {
        _requisitionService = requisitionService;
        _requisitionSearchQuery = requisitionSearchQuery;
    }

    public async Task<IReadOnlyDictionary<Guid, RequisitionDeliverySource>>
        GetRequisitionsAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default)
    {
        var references = await _requisitionSearchQuery.GetReferencesAsync(
            requisitionIds,
            cancellationToken);

        return references.ToDictionary(
            pair => pair.Key,
            pair => new RequisitionDeliverySource(
                pair.Value.Id,
                pair.Value.RequisitionNumber,
                pair.Value.Status,
                pair.Value.DepartmentId,
                []));
    }

    public async Task<IReadOnlyCollection<RequisitionDeliverySource>>
        SearchRequisitionsAsync(
            string query,
            int limit,
            CancellationToken cancellationToken = default)
    {
        var matches = await _requisitionSearchQuery.SearchAsync(
            query,
            departmentId: null,
            hasGlobalAccess: true,
            limit,
            cancellationToken);

        return matches
            .Select(match => new RequisitionDeliverySource(
                match.Id,
                match.RequisitionNumber,
                match.Status,
                match.DepartmentId,
                []))
            .ToArray();
    }

public async Task<RequisitionDeliverySource?> GetRequisitionAsync(
    Guid requisitionId,
    CancellationToken cancellationToken = default)
    {
        // Delivery preparation is a shared, cross-department workflow. The
        // requisition lookup is a trusted integration read; the Delivery
        // functional permissions decide who may prepare a delivery.
        var requisition = await _requisitionService.GetByIdForIntegrationAsync(
            requisitionId,
            cancellationToken);

        return requisition is null
            ? null
            : new RequisitionDeliverySource(
                requisition.Id,
                requisition.RequisitionNumber,
                requisition.Status,
                requisition.DepartmentId,
                requisition.Items
                    .Select(item => new RequisitionDeliveryItemSource(
                        item.InventoryItemId,
                        item.QuantityRequested))
                    .ToArray());
    }
}
