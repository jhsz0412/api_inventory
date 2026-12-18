using Delivery.Application.Contracts;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.Api.Integrations;

public sealed class DeliveryIssuanceLookup(
    IRequisitionIssuanceService issuanceService,
    RequisitionsDbContext requisitions) : IDeliveryIssuanceLookup
{
    public async Task<DeliveryIssuanceSource?> GetIssuanceAsync(
        Guid issuanceId,
        CancellationToken cancellationToken = default)
    {
        var detail = await issuanceService.GetByIdForIntegrationAsync(issuanceId, cancellationToken);

        return detail is null
            ? null
            : new DeliveryIssuanceSource(
                detail.Id,
                detail.IssuanceNumber,
                detail.RequisitionId,
                detail.Status,
                detail.Items.Select(item => new DeliveryIssuanceLineSource(
                    item.InventoryItemId, item.StorageLocationId, item.QuantityIssued,
                    item.ItemName, item.UnitOfMeasure, item.StorageLocationCode, item.WarehouseName))
                    .ToArray());
    }

    public async Task<IReadOnlyList<DeliveryIssuanceSource>> GetIssuancesAsync(
        IReadOnlyCollection<Guid>? issuanceIds,
        CancellationToken cancellationToken = default)
    {
        var query = requisitions.RequisitionIssuances.AsNoTracking();

        if (issuanceIds is not null)
        {
            if (issuanceIds.Count == 0)
                return [];

            var references = await query.Where(issuance => issuanceIds.Contains(issuance.Id))
                .Select(issuance => new { issuance.Id, issuance.IssuanceNumber, issuance.RequisitionId, issuance.Status })
                .ToListAsync(cancellationToken);
            return references.Select(issuance => new DeliveryIssuanceSource(issuance.Id,
                issuance.IssuanceNumber, issuance.RequisitionId, issuance.Status.ToString(), [])).ToArray();
        }

        var issued = await query.Where(issuance => issuance.Status == RequisitionIssuanceStatus.Issued)
            .OrderByDescending(issuance => issuance.IssuedAtUtc)
            .Include(issuance => issuance.Items)
            .ToListAsync(cancellationToken);

        return issued.Select(issuance => new DeliveryIssuanceSource(
            issuance.Id, issuance.IssuanceNumber, issuance.RequisitionId, issuance.Status.ToString(),
            issuance.Items.Select(item => new DeliveryIssuanceLineSource(
                item.InventoryItemId, item.StorageLocationId, item.QuantityIssued)).ToArray()))
            .ToArray();
    }
}
