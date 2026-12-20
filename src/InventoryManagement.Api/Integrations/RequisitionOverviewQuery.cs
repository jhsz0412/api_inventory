using Approvals.Infrastructure.Persistence;
using BuildingBlocks.Application.Security;
using Delivery.Application.Interfaces;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;
using Fulfillment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.Api.Integrations;

// The host coordinates module-owned reads, as with the existing delivery and
// approval adapters. No module takes a dependency on another module's context.
public sealed class RequisitionOverviewQuery(
    RequisitionsDbContext requisitions,
    ApprovalsDbContext approvals,
    FulfillmentDbContext fulfillments,
    IDeliveryRepository deliveries,
    Requisitions.Application.Contracts.IProcessingDepartmentDirectory processingDepartments,
    IAccessContextProvider accessContext) : IRequisitionOverviewQuery
{
    public async Task<RequisitionOverviewResponse> GetAsync(CancellationToken cancellationToken)
    {
        var access = await accessContext.GetAsync(cancellationToken);
        if (access is null || (!access.HasGlobalAccess && access.DepartmentId is null))
            throw new UnauthorizedAccessException("Department access is required to view the requisition overview.");

        var processing = !access.HasGlobalAccess && access.HasPermission("fulfillment.read") &&
            access.DepartmentId == await processingDepartments.GetProcessingDepartmentIdAsync(cancellationToken);
        var scope = access.HasGlobalAccess ? "Global" : processing ? "ProcessingDepartment" : "Department";

        // Only compact header projections are loaded, never requisition items,
        // employee records, inventory lookups or full response graphs.
        var query = requisitions.Requisitions.AsNoTracking();
        IReadOnlyCollection<Progress> records = [];
        if (processing)
        {
            records = await fulfillments.FulfillmentRecords.AsNoTracking()
                .Where(record => record.ProcessingDepartmentId == access.DepartmentId)
                .Select(record => new Progress(record.Id, record.RequisitionId, record.Status))
                .ToArrayAsync(cancellationToken);
            var recordIds = records.Select(record => record.RequisitionId).ToArray();
            var eligibleIds = await approvals.RequisitionApprovals.AsNoTracking()
                .Where(approval => approval.IsCompleted && !approval.IsRejected && approval.CompletedAtUtc != null)
                .Select(approval => approval.RequisitionId).ToArrayAsync(cancellationToken);
            query = query.Where(row => recordIds.Contains(row.Id) ||
                (eligibleIds.Contains(row.Id) && row.Items.Any() &&
                 (row.Status == RequisitionStatus.Approved || row.Status == RequisitionStatus.FulfillmentInProgress)));
        }
        else if (!access.HasGlobalAccess)
            query = query.Where(row => row.DepartmentId == access.DepartmentId);

        var rows = await query.OrderByDescending(row => row.RequestedAtUtc).ThenByDescending(row => row.Id)
            .Select(row => new { row.Id, row.RequisitionNumber, row.DepartmentId, row.RequestedAtUtc, row.Status })
            .ToArrayAsync(cancellationToken);
        var ids = rows.Select(row => row.Id).ToArray();
        if (!processing && ids.Length > 0)
            records = await fulfillments.FulfillmentRecords.AsNoTracking()
                .Where(record => ids.Contains(record.RequisitionId))
                .Select(record => new Progress(record.Id, record.RequisitionId, record.Status))
                .ToArrayAsync(cancellationToken);
        var openExceptions = ids.Length == 0 ? 0 : await fulfillments.Set<DeliveryReceivingException>().AsNoTracking()
            .CountAsync(exception => ids.Contains(exception.RequisitionId) && exception.Status != ReceivingExceptionStatus.Resolved,
                cancellationToken);
        var deliveryRows = ids.Length == 0 ? [] : await deliveries.GetSummariesAsync(ids, cancellationToken);
        var activeApprovalIds = ids.Length == 0 ? [] : await approvals.RequisitionApprovals.AsNoTracking()
            .Where(approval => ids.Contains(approval.RequisitionId) && !approval.IsCompleted && !approval.IsRejected && !approval.IsCancelled)
            .Select(approval => approval.RequisitionId).ToArrayAsync(cancellationToken);

        var activeApprovals = activeApprovalIds.ToHashSet();
        var activeFulfillments = records.Where(record => record.Status is not (FulfillmentStatus.Completed or FulfillmentStatus.Cancelled))
            .Select(record => record.RequisitionId).ToHashSet();
        var counts = Enum.GetNames<RequisitionStatus>().ToDictionary(status => status, _ => 0);
        foreach (var row in rows) counts[row.Status.ToString()]++;
        counts["ApprovalInProgress"] = rows.Count(row => row.Status == RequisitionStatus.Submitted && activeApprovals.Contains(row.Id));
        // Submitted and approval-in-progress are intentionally overlapping:
        // Submitted is the requisition state; the latter requires an active workflow.
        counts["FulfillmentInProgress"] = rows.Count(row => row.Status == RequisitionStatus.FulfillmentInProgress ||
            activeFulfillments.Contains(row.Id));
        counts["Dispatched"] = deliveryRows.Where(row => row.DispatchedAtUtc != null).Select(row => row.RequisitionId).Distinct().Count();
        counts["PartiallyReceived"] = records.Where(record => record.Status == FulfillmentStatus.PartiallyReceived)
            .Select(record => record.RequisitionId).Distinct().Count();
        counts["Completed"] = records.Where(record => record.Status == FulfillmentStatus.Completed)
            .Select(record => record.RequisitionId).Distinct().Count();
        counts["OpenExceptions"] = openExceptions;
        var byRequisition = records.ToLookup(record => record.RequisitionId);
        return new(scope, rows.Length, counts, rows.Take(10).Select(row => new RequisitionOverviewRecentResponse(
            row.Id, row.RequisitionNumber, row.DepartmentId, row.RequestedAtUtc, row.Status.ToString(),
            byRequisition[row.Id].FirstOrDefault()?.Id)).ToArray());
    }

    private sealed record Progress(Guid Id, Guid RequisitionId, FulfillmentStatus Status);
}
