using Delivery.Application.DTOs;
using Delivery.Application.Interfaces;
using Fulfillment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Contracts;
using Requisitions.Application.Interfaces;
using Requisitions.Application.Search;

namespace InventoryManagement.Api.Integrations;

public sealed class RequisitionDeliveryLookup(
    IRequisitionService requisitionService,
    IRequisitionSearchQuery requisitionSearchQuery,
    IRequisitionOrganizationDirectory organizationDirectory,
    FulfillmentDbContext fulfillment) : IRequisitionDeliveryLookup
{
    // Universal search uses these lightweight references for departmental visibility.
    public async Task<IReadOnlyDictionary<Guid, RequisitionDeliverySource>> GetRequisitionsAsync(
        IReadOnlyCollection<Guid> requisitionIds,
        CancellationToken cancellationToken = default)
    {
        var references = await requisitionSearchQuery.GetReferencesAsync(requisitionIds, cancellationToken);

        return references.ToDictionary(pair => pair.Key, pair => new RequisitionDeliverySource(
            pair.Value.Id, pair.Value.RequisitionNumber, pair.Value.Status, pair.Value.DepartmentId, []));
    }

    public async Task<IReadOnlyDictionary<Guid, RequisitionDeliverySource>> GetDispatchReferencesAsync(
        IReadOnlyCollection<Guid> requisitionIds, CancellationToken cancellationToken = default)
    {
        var references = await GetRequisitionsAsync(requisitionIds, cancellationToken);
        if (references.Count == 0)
            return references;

        var departmentIds = references.Values.Select(reference => reference.DepartmentId).Distinct().ToArray();
        var departments = await organizationDirectory.GetDepartmentsAsync(departmentIds, cancellationToken);
        var records = await fulfillment.FulfillmentRecords.AsNoTracking()
            .Where(record => requisitionIds.Contains(record.RequisitionId))
            .Select(record => new { record.RequisitionId, record.Id })
            .ToDictionaryAsync(record => record.RequisitionId, record => record.Id, cancellationToken);

        return references.ToDictionary(pair => pair.Key, pair => pair.Value with
        {
            DepartmentName = departments.GetValueOrDefault(pair.Value.DepartmentId)?.Name,
            FulfillmentId = records.TryGetValue(pair.Key, out var id) ? id : null
        });
    }

    public async Task<IReadOnlyCollection<RequisitionDeliverySource>> SearchRequisitionsAsync(
        string query,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var matches = await requisitionSearchQuery.SearchAsync(query,
            departmentId: null, hasGlobalAccess: true, limit, cancellationToken);

        return matches.Select(match => new RequisitionDeliverySource(
            match.Id, match.RequisitionNumber, match.Status, match.DepartmentId, [])).ToArray();
    }

    public async Task<RequisitionDeliverySource?> GetRequisitionAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        var requisition = await requisitionService.GetByIdForIntegrationAsync(requisitionId, cancellationToken);

        return requisition is null
            ? null
            : new RequisitionDeliverySource(requisition.Id, requisition.RequisitionNumber,
                requisition.Status, requisition.DepartmentId, requisition.Items.Select(item =>
                    new RequisitionDeliveryItemSource(item.InventoryItemId, item.QuantityRequested)).ToArray());
    }
}
