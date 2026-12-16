using Fulfillment.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Routes formal fulfillment issuance through the existing Requisitions
/// issuance service. That service keeps its validation, idempotency, row
/// locking, and single stock deduction transaction.
/// </summary>
public sealed class FulfillmentIssuanceGateway(
    IRequisitionIssuanceService issuanceService)
    : IFulfillmentIssuanceGateway
{
    public async Task<FulfillmentIssuanceResult> IssueAsync(
        Guid requisitionId,
        Guid issuedByEmployeeId,
        Guid requestId,
        IReadOnlyCollection<FulfillmentIssuanceLineRequest> lines,
        string? remarks,
        CancellationToken cancellationToken = default)
    {
        var request = new CreateRequisitionIssuanceRequest
        {
            RequestId = requestId,
            Remarks = remarks,
            Items = lines
                .Select(line => new CreateRequisitionIssuanceItemRequest
                {
                    RequisitionItemId = line.RequisitionItemId,
                    StorageLocationId = line.StorageLocationId,
                    QuantityIssued = line.QuantityIssued
                })
                .ToList()
        };

        var issuance = await issuanceService.CreateAsync(
            requisitionId,
            request,
            issuedByEmployeeId,
            cancellationToken);

        return new FulfillmentIssuanceResult(
            issuance.Id,
            issuance.IssuanceNumber,
            issuance.RequisitionId,
            issuance.IssuedAtUtc,
            issuance.Status,
            issuance.Items
                .Select(item => new FulfillmentIssuanceResultLine(
                    item.RequisitionItemId,
                    item.InventoryItemId,
                    item.StorageLocationId,
                    item.QuantityIssued))
                .ToArray());
    }

    public async Task<IReadOnlyCollection<FulfillmentIssuanceHistoryItem>>
        GetHistoryAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default)
    {
        var issuances = await issuanceService.GetByRequisitionIdAsync(
            requisitionId,
            cancellationToken);

        var result = new List<FulfillmentIssuanceHistoryItem>();

        foreach (var issuance in issuances)
        {
            var detail = await issuanceService.GetByIdForIntegrationAsync(
                issuance.Id,
                cancellationToken);

            result.Add(new FulfillmentIssuanceHistoryItem(
                issuance.Id,
                issuance.IssuanceNumber,
                issuance.IssuedAtUtc,
                issuance.Status,
                detail?.Remarks ?? issuance.Remarks,
                detail?.IssuedBy?.EmployeeId,
                detail?.Items
                    .Select(item => new FulfillmentIssuanceResultLine(
                        item.RequisitionItemId,
                        item.InventoryItemId,
                        item.StorageLocationId,
                        item.QuantityIssued))
                    .ToArray()
                    ?? []));
        }

        return result;
    }
}
