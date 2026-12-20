using Approvals.Domain.Enums;
using Approvals.Infrastructure.Persistence;
using BuildingBlocks.Application.Security;
using Delivery.Infrastructure.Persistence;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;
using Fulfillment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Planning.Infrastructure.Persistence;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.Api.Integrations;

// A read adapter over existing records, not an audit writer. Every source is
// restricted to authorized requisition IDs before events are combined.
public sealed class RequisitionHistoryQuery(
    RequisitionsDbContext requisitions, ApprovalsDbContext approvals, FulfillmentDbContext fulfillment,
    DeliveryDbContext delivery, PlanningDbContext planning, IRequisitionOrganizationDirectory organization,
    IRequisitionApprovalSummaryProvider approvalVisibility, IProcessingDepartmentDirectory processingDepartments,
    IAccessContextProvider accessContext) : IRequisitionHistoryQuery
{
    public async Task<RequisitionHistoryResponse> GetAsync(RequisitionHistoryRequest request, CancellationToken cancellationToken)
    {
        Validate(request);
        var access = await accessContext.GetAsync(cancellationToken);
        return (await ReadAsync(access, null, request, cancellationToken)).History;
    }

    public async Task<RequisitionHistoryDetailResponse?> GetByIdAsync(Guid id, RequisitionHistoryRequest request, CancellationToken cancellationToken)
    {
        Validate(request);
        var access = await accessContext.GetAsync(cancellationToken);
        var result = await ReadAsync(access, id, request, cancellationToken);
        return result.Detail is null ? null : new(result.Detail, result.History);
    }

    private async Task<IQueryable<Requisition>> ScopeAsync(AccessContext? access, Guid? id, CancellationToken token)
    {
        var query = requisitions.Requisitions.AsNoTracking();
        if (id.HasValue) query = query.Where(row => row.Id == id.Value);
        if (access is null) return query.Where(_ => false);
        if (access.HasGlobalAccess) return query;
        if (id is Guid assignedId && await approvalVisibility.IsAssignedApproverAsync(assignedId, access.EmployeeId, token)) return query;
        if (access.DepartmentId is not Guid department) return query.Where(_ => false);
        if (!access.HasPermission("fulfillment.read") || department != await processingDepartments.GetProcessingDepartmentIdAsync(token))
            return query.Where(row => row.DepartmentId == department);
        var recorded = await fulfillment.FulfillmentRecords.AsNoTracking().Where(row => row.ProcessingDepartmentId == department)
            .Select(row => row.RequisitionId).ToArrayAsync(token);
        var approved = await approvals.RequisitionApprovals.AsNoTracking().Where(row => row.IsCompleted && !row.IsRejected && row.CompletedAtUtc != null)
            .Select(row => row.RequisitionId).ToArrayAsync(token);
        return query.Where(row => (id.HasValue && row.DepartmentId == department) || recorded.Contains(row.Id) ||
            (approved.Contains(row.Id) && row.Items.Any() && (row.Status == RequisitionStatus.Approved || row.Status == RequisitionStatus.FulfillmentInProgress)));
    }

    private async Task<(RequisitionHistorySummary? Detail, RequisitionHistoryResponse History)> ReadAsync(
        AccessContext? access, Guid? id, RequisitionHistoryRequest request, CancellationToken token)
    {
        var scoped = await ScopeAsync(access, id, token);
        var headers = await scoped.Select(row => new { row.Id, row.RequisitionNumber, row.RequestedByEmployeeId,
            row.DepartmentId, row.FiscalYearId, row.Status, row.Purpose, row.RequestedAtUtc }).ToArrayAsync(token);
        if (headers.Length == 0) return (null, new([], [], 0, request.Page, request.PageSize, [], [], []));
        var creatorIds = headers.Select(row => row.RequestedByEmployeeId).Distinct().ToArray();
        var creators = await organization.GetEmployeesAsync(creatorIds, token);
        var departments = await organization.GetDepartmentsAsync(headers.Select(row => row.DepartmentId).Distinct().ToArray(), token);
        var yearIds = headers.Select(row => row.FiscalYearId).Distinct().ToArray();
        var years = await planning.FiscalYears.AsNoTracking().Where(row => yearIds.Contains(row.Id))
            .Select(row => new { row.Id, row.Code, row.Name }).ToArrayAsync(token);
        var summaries = headers.ToDictionary(row => row.Id, row => new RequisitionHistorySummary(row.Id, row.RequisitionNumber,
            row.RequestedByEmployeeId, creators.GetValueOrDefault(row.RequestedByEmployeeId)?.DisplayName,
            row.DepartmentId, departments.GetValueOrDefault(row.DepartmentId)?.Name, row.FiscalYearId,
            years.FirstOrDefault(year => year.Id == row.FiscalYearId)?.Code, row.Status.ToString(), row.Purpose));
        var selected = headers.Where(row => (string.IsNullOrWhiteSpace(request.Search) || row.RequisitionNumber.Contains(request.Search.Trim(), StringComparison.OrdinalIgnoreCase)) &&
            (!request.CreatorId.HasValue || row.RequestedByEmployeeId == request.CreatorId) &&
            (string.IsNullOrEmpty(request.Status) || row.Status.ToString() == request.Status) &&
            (!request.FiscalYearId.HasValue || row.FiscalYearId == request.FiscalYearId)).ToArray();
        var ids = selected.Select(row => row.Id).ToArray();
        var processingId = access is null ? null : await processingDepartments.GetProcessingDepartmentIdAsync(token);
        var operational = access is not null && (access.HasGlobalAccess || access.DepartmentId == processingId && processingId.HasValue);
        if (operational && !access!.HasGlobalAccess && id.HasValue)
        {
            // An approval assignment grants record review, not internal
            // operational history outside the caller's processing scope.
            var recorded = await fulfillment.FulfillmentRecords.AsNoTracking().AnyAsync(row => row.RequisitionId == id.Value && row.ProcessingDepartmentId == processingId, token);
            var eligible = headers.Any(row => row.Status is RequisitionStatus.Approved or RequisitionStatus.FulfillmentInProgress) &&
                await approvals.RequisitionApprovals.AsNoTracking().AnyAsync(row => row.RequisitionId == id.Value && row.IsCompleted && !row.IsRejected && row.CompletedAtUtc != null, token);
            operational = recorded || eligible;
        }
        var preparation = operational && access!.HasPermission("fulfillment.read");
        var returns = operational && access!.HasPermission("requisitions.returns.read");
        var corrections = operational && access!.HasPermission("requisitions.corrections.read");
        var events = ids.Length == 0 ? [] : await EventsAsync(ids, preparation, returns, corrections, token);
        events.AddRange(selected.Select(row => new RequisitionHistoryEvent($"created:{row.Id}", row.Id, row.RequisitionNumber,
            "Created", "Requisitions", row.RequestedAtUtc, row.RequestedByEmployeeId)));
        // Stable source IDs preserve distinct actions; mirrored fulfillment
        // document events are removed by reference in EventsAsync, not by time.
        var numbered = events.Select(row => row with { RequisitionNumber = summaries[row.RequisitionId].RequisitionNumber }).ToArray();
        var actions = numbered.Select(row => row.Action).Distinct().Order(StringComparer.Ordinal).ToArray();
        var from = request.FromDate?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var to = request.ToDate?.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
        var filtered = numbered.Where(row => (string.IsNullOrEmpty(request.Action) || row.Action == request.Action) &&
            (!from.HasValue || row.OccurredAtUtc >= from) && (!to.HasValue || row.OccurredAtUtc <= to)).ToArray();
        var page = filtered.OrderByDescending(row => row.OccurredAtUtc).ThenBy(row => row.Id, StringComparer.Ordinal)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToArray();
        var actors = await organization.GetEmployeesAsync(page.Where(row => row.ActorEmployeeId.HasValue)
            .Select(row => row.ActorEmployeeId!.Value).Distinct().ToArray(), token);
        var labeled = page.Select(row => row with { Actor = row.ActorEmployeeId.HasValue ? actors.GetValueOrDefault(row.ActorEmployeeId.Value)?.DisplayName : null }).ToArray();
        return (id.HasValue ? summaries.GetValueOrDefault(id.Value) : null,
            new(labeled, page.Select(row => summaries[row.RequisitionId]).DistinctBy(row => row.Id).ToArray(), filtered.Length,
                request.Page, request.PageSize, creatorIds.Select(creator => new RequisitionListOption(creator,
                    creators.GetValueOrDefault(creator)?.DisplayName ?? creator.ToString())).OrderBy(row => row.Label).ToArray(),
                years.OrderByDescending(row => row.Code).Select(row => new RequisitionListOption(row.Id, $"{row.Code} — {row.Name}")).ToArray(), actions));
    }

    private async Task<List<RequisitionHistoryEvent>> EventsAsync(Guid[] ids, bool preparation, bool returns, bool corrections, CancellationToken token)
    {
        var result = new List<RequisitionHistoryEvent>();
        var audit = await approvals.ApprovalAuditLogs.AsNoTracking().Where(row => row.RequisitionId.HasValue && ids.Contains(row.RequisitionId.Value))
            .Select(row => new { row.Id, RequisitionId = row.RequisitionId!.Value, row.Action, row.SequenceOrder, row.ActorEmployeeId,
                row.OccurredAtUtc, row.PreviousStatus, row.NewStatus, row.Comments }).ToArrayAsync(token);
        result.AddRange(audit.Select(row => new RequisitionHistoryEvent($"approval:{row.Id}", row.RequisitionId, "", row.Action.ToString(),
            "Approvals", row.OccurredAtUtc, row.ActorEmployeeId, PreviousStatus: row.PreviousStatus, NewStatus: row.NewStatus, Remarks: row.Comments)));
        var processes = await approvals.RequisitionApprovals.AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .Select(row => new { row.RequisitionId, row.StartedAtUtc, row.CompletedAtUtc, row.IsCompleted, row.IsRejected }).ToArrayAsync(token);
        var steps = await approvals.RequisitionApprovals.AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .SelectMany(row => row.Steps, (approval, step) => new { approval.RequisitionId, step.Id, step.SequenceOrder,
                step.ApproverEmployeeId, step.Status, step.ActedAtUtc, step.Comments }).ToArrayAsync(token);
        foreach (var process in processes)
        {
            if (!audit.Any(row => row.RequisitionId == process.RequisitionId && row.Action == ApprovalAuditAction.ApprovalStarted))
                result.Add(new($"approval-start:{process.RequisitionId}", process.RequisitionId, "", "ApprovalStarted", "Approvals", process.StartedAtUtc));
            var action = process.IsRejected ? ApprovalAuditAction.ApprovalRejected : ApprovalAuditAction.ApprovalCompleted;
            if ((process.IsCompleted || process.IsRejected) && process.CompletedAtUtc.HasValue && !audit.Any(row => row.RequisitionId == process.RequisitionId && row.Action == action))
                result.Add(new($"approval-end:{process.RequisitionId}", process.RequisitionId, "", action.ToString(), "Approvals", process.CompletedAtUtc.Value));
        }
        foreach (var step in steps.Where(row => row.ActedAtUtc.HasValue))
        {
            var action = step.Status switch
            {
                ApprovalStepStatus.Approved => ApprovalAuditAction.StepApproved,
                ApprovalStepStatus.Returned => ApprovalAuditAction.ApprovalReturned,
                _ => ApprovalAuditAction.StepRejected
            };
            if (!audit.Any(row => row.RequisitionId == step.RequisitionId && row.Action == action && row.SequenceOrder == step.SequenceOrder))
                result.Add(new($"step:{step.Id}", step.RequisitionId, "", action.ToString(), "Approvals", step.ActedAtUtc!.Value,
                    step.ApproverEmployeeId, NewStatus: step.Status.ToString(), Remarks: step.Comments));
        }
        var issuances = await requisitions.RequisitionIssuances.AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .Select(row => new { row.Id, row.RequisitionId, row.IssuanceNumber, row.ClientRequestId, row.Status, row.IssuedAtUtc, row.UpdatedAtUtc, row.IssuedByEmployeeId, row.Remarks }).ToArrayAsync(token);
        foreach (var row in issuances.Where(row => row.Status != RequisitionIssuanceStatus.Draft))
        {
            result.Add(new($"issuance:{row.Id}", row.RequisitionId, "", "IssuanceRecorded", "Requisitions", row.IssuedAtUtc, row.IssuedByEmployeeId,
                NewStatus: "Issued", Remarks: row.Status == RequisitionIssuanceStatus.Cancelled ? null : row.Remarks, IssuanceId: row.Id, IssuanceNumber: row.IssuanceNumber));
            if (row.Status == RequisitionIssuanceStatus.Cancelled)
                result.Add(new($"issuance-cancel:{row.Id}", row.RequisitionId, "", "IssuanceCancelled", "Requisitions", row.UpdatedAtUtc,
                    PreviousStatus: "Issued", NewStatus: "Cancelled", Remarks: row.Remarks, IssuanceId: row.Id, IssuanceNumber: row.IssuanceNumber));
        }
        var issuanceNumbers = issuances.ToDictionary(row => row.Id, row => row.IssuanceNumber);
        var shipping = await delivery.Deliveries.AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .Select(row => new { row.Id, row.RequisitionId, row.DeliveryNumber, row.IssuanceId, row.ClientRequestId, row.CreatedAtUtc,
                row.ReadyForDispatchAtUtc, row.ReadyForDispatchByEmployeeId, row.DispatchedAtUtc, row.DispatchedByEmployeeId, row.DispatchRemarks }).ToArrayAsync(token);
        foreach (var row in shipping)
        {
            var issue = row.IssuanceId.HasValue ? issuanceNumbers.GetValueOrDefault(row.IssuanceId.Value) : null;
            result.Add(new($"delivery:{row.Id}", row.RequisitionId, "", "DeliveryCreated", "Delivery", row.CreatedAtUtc,
                DeliveryId: row.Id, DeliveryNumber: row.DeliveryNumber, IssuanceId: row.IssuanceId, IssuanceNumber: issue));
            if (row.ReadyForDispatchAtUtc.HasValue) result.Add(new($"ready:{row.Id}", row.RequisitionId, "", "ReadyForDispatch", "Delivery", row.ReadyForDispatchAtUtc.Value,
                row.ReadyForDispatchByEmployeeId, NewStatus: "ReadyForDispatch", DeliveryId: row.Id, DeliveryNumber: row.DeliveryNumber, IssuanceId: row.IssuanceId, IssuanceNumber: issue));
            if (row.DispatchedAtUtc.HasValue) result.Add(new($"dispatched:{row.Id}", row.RequisitionId, "", "Dispatched", "Delivery", row.DispatchedAtUtc.Value,
                row.DispatchedByEmployeeId, NewStatus: "Dispatched", Remarks: row.DispatchRemarks, DeliveryId: row.Id, DeliveryNumber: row.DeliveryNumber, IssuanceId: row.IssuanceId, IssuanceNumber: issue));
        }
        var deliveryNumbers = shipping.ToDictionary(row => row.Id, row => row.DeliveryNumber);
        var deliveryIssuances = shipping.ToDictionary(row => row.Id, row => row.IssuanceId);
        var receipts = await fulfillment.Set<DeliveryReceipt>().AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .Select(row => new { row.Id, row.RequisitionId, row.DeliveryId, row.IssuanceId, row.RecordedByEmployeeId, row.ReceivedAtUtc,
                row.PreviousStatus, row.NewStatus, row.Remarks }).ToArrayAsync(token);
        result.AddRange(receipts.Select(row => new RequisitionHistoryEvent($"receipt:{row.Id}", row.RequisitionId, "", "Received", "Receiving", row.ReceivedAtUtc,
            row.RecordedByEmployeeId, PreviousStatus: row.PreviousStatus, NewStatus: row.NewStatus, Remarks: row.Remarks,
            DeliveryId: row.DeliveryId, DeliveryNumber: deliveryNumbers.GetValueOrDefault(row.DeliveryId), IssuanceId: row.IssuanceId, IssuanceNumber: issuanceNumbers.GetValueOrDefault(row.IssuanceId))));
        var discrepancies = await fulfillment.Set<DeliveryReceivingException>().AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .Select(row => new { row.Id, row.RequisitionId, row.DeliveryId, row.Type, row.RecordedAtUtc, row.RecordedByEmployeeId, row.Description,
                row.ReviewedAtUtc, row.ReviewedByEmployeeId, row.ResolvedAtUtc, row.ResolvedByEmployeeId, row.ResolutionRemarks, row.ActionTaken, row.RelatedReturnId }).ToArrayAsync(token);
        foreach (var row in discrepancies)
        {
            var issuanceId = deliveryIssuances.GetValueOrDefault(row.DeliveryId);
            var basis = new RequisitionHistoryEvent($"exception:{row.Id}", row.RequisitionId, "", "ExceptionRecorded", "Receiving", row.RecordedAtUtc,
                row.RecordedByEmployeeId, NewStatus: "Open", Remarks: row.Description, DeliveryId: row.DeliveryId,
                DeliveryNumber: deliveryNumbers.GetValueOrDefault(row.DeliveryId), IssuanceId: issuanceId,
                IssuanceNumber: issuanceId.HasValue ? issuanceNumbers.GetValueOrDefault(issuanceId.Value) : null,
                ExceptionId: row.Id, ExceptionType: row.Type.ToString(), ExceptionStatus: "Open");
            result.Add(basis);
            if (row.ReviewedAtUtc.HasValue) result.Add(basis with { Id = $"review:{row.Id}", Action = "ExceptionUnderReview", OccurredAtUtc = row.ReviewedAtUtc.Value,
                ActorEmployeeId = row.ReviewedByEmployeeId, PreviousStatus = "Open", NewStatus = "UnderReview", ExceptionStatus = "UnderReview", Remarks = null });
            if (row.ResolvedAtUtc.HasValue) result.Add(basis with { Id = $"resolved:{row.Id}", Action = "ExceptionResolved", OccurredAtUtc = row.ResolvedAtUtc.Value,
                ActorEmployeeId = row.ResolvedByEmployeeId, PreviousStatus = "UnderReview", NewStatus = "Resolved", ExceptionStatus = "Resolved",
                Remarks = string.Join(" · ", new[] { row.ResolutionRemarks, row.ActionTaken }.Where(value => !string.IsNullOrWhiteSpace(value))) });
        }
        var returnRows = returns ? await fulfillment.Set<DeliveryReceivingReturn>().AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .Select(row => new { row.Id, row.RequisitionId, row.DeliveryId, row.IssuanceId, row.ProcessedByEmployeeId, row.ReturnedAtUtc, row.Reason, row.WarehouseReturnId, row.WarehouseReturnNumber }).ToArrayAsync(token) : [];
        foreach (var row in returnRows)
        {
            var exception = discrepancies.FirstOrDefault(item => item.RelatedReturnId == row.Id || (row.WarehouseReturnId.HasValue && item.RelatedReturnId == row.WarehouseReturnId));
            result.Add(new($"return:{row.Id}", row.RequisitionId, "", "DeliveryReturnRecorded", "Receiving", row.ReturnedAtUtc, row.ProcessedByEmployeeId,
                Remarks: row.Reason, DeliveryId: row.DeliveryId, DeliveryNumber: deliveryNumbers.GetValueOrDefault(row.DeliveryId), IssuanceId: row.IssuanceId,
                IssuanceNumber: issuanceNumbers.GetValueOrDefault(row.IssuanceId), ExceptionId: exception?.Id, ExceptionType: exception?.Type.ToString(), RelatedReference: row.WarehouseReturnNumber));
        }
        if (returns)
        {
            var linkedIds = returnRows.Where(row => row.WarehouseReturnId.HasValue).Select(row => row.WarehouseReturnId!.Value).ToArray();
            var warehouseReturns = await requisitions.RequisitionIssuanceReturns.AsNoTracking().Where(row => ids.Contains(row.RequisitionId) && !linkedIds.Contains(row.Id))
                .Select(row => new { row.Id, row.RequisitionId, row.IssuanceDocumentId, row.ReferenceNumber, row.ReturnedAtUtc, row.ReturnedByEmployeeId, row.Remarks }).ToArrayAsync(token);
            result.AddRange(warehouseReturns.Select(row => new RequisitionHistoryEvent($"warehouse-return:{row.Id}", row.RequisitionId, "", "WarehouseReturnRecorded", "Requisitions", row.ReturnedAtUtc,
                row.ReturnedByEmployeeId, Remarks: row.Remarks, IssuanceId: row.IssuanceDocumentId, IssuanceNumber: issuanceNumbers.GetValueOrDefault(row.IssuanceDocumentId), RelatedReference: row.ReferenceNumber)));
        }
        if (corrections)
        {
            var corrected = await requisitions.RequisitionIssuanceCorrections.AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
                .Select(row => new { row.Id, row.RequisitionId, row.IssuanceDocumentId, row.ReferenceNumber, row.CorrectedAtUtc, row.CorrectedByEmployeeId, row.Remarks }).ToArrayAsync(token);
            result.AddRange(corrected.Select(row => new RequisitionHistoryEvent($"correction:{row.Id}", row.RequisitionId, "", "IssuanceCorrected", "Requisitions", row.CorrectedAtUtc,
                row.CorrectedByEmployeeId, Remarks: row.Remarks, IssuanceId: row.IssuanceDocumentId, IssuanceNumber: issuanceNumbers.GetValueOrDefault(row.IssuanceDocumentId), RelatedReference: row.ReferenceNumber)));
        }
        var raw = await fulfillment.FulfillmentEvents.AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .Select(row => new { row.Id, row.RequisitionId, row.EventType, row.EmployeeId, row.OccurredAtUtc, row.Remarks, row.ReferenceNumber }).ToArrayAsync(token);
        foreach (var row in raw)
        {
            var type = row.EventType;
            // These events mirror canonical documents/ledgers; match references
            // rather than dropping all events of the type (older data may lack a document).
            var reference = row.ReferenceNumber;
            var mirrored = !string.IsNullOrEmpty(reference) && (type == FulfillmentEventType.InventoryIssued && issuances.Any(item => item.RequisitionId == row.RequisitionId && (reference == item.ClientRequestId?.ToString("D") || reference == item.Id.ToString("D") || reference == item.IssuanceNumber)) ||
                type == FulfillmentEventType.DeliveryCreated && shipping.Any(item => item.RequisitionId == row.RequisitionId && (reference == item.Id.ToString("D") || reference == item.DeliveryNumber || reference == item.ClientRequestId?.ToString("D"))) ||
                type == FulfillmentEventType.ItemsReceived && receipts.Any(item => item.RequisitionId == row.RequisitionId && reference == item.Id.ToString("D")) ||
                (type == FulfillmentEventType.ReceivingDiscrepancyReported && discrepancies.Any(item => item.RequisitionId == row.RequisitionId && reference == item.Id.ToString("D")) ||
                 type == FulfillmentEventType.ReceivingDiscrepancyUnderReview && discrepancies.Any(item => item.RequisitionId == row.RequisitionId && item.ReviewedAtUtc.HasValue && reference == item.Id.ToString("D")) ||
                 type == FulfillmentEventType.ReceivingDiscrepancyResolved && discrepancies.Any(item => item.RequisitionId == row.RequisitionId && item.ResolvedAtUtc.HasValue && reference == item.Id.ToString("D"))) ||
                type == FulfillmentEventType.DeliveryReturnRecorded && returnRows.Any(item => item.RequisitionId == row.RequisitionId && reference == item.Id.ToString("D")));
            if (mirrored || type == FulfillmentEventType.DeliveryReturnRecorded && !returns) continue;
            var safe = type is FulfillmentEventType.FulfillmentCreated or FulfillmentEventType.FulfillmentAccepted or FulfillmentEventType.ItemsVerified or FulfillmentEventType.InventoryIssued or
                FulfillmentEventType.DeliveryCreated or FulfillmentEventType.ItemsReceived or FulfillmentEventType.FulfillmentCompleted or FulfillmentEventType.FulfillmentPlacedOnHold or FulfillmentEventType.FulfillmentResumed or FulfillmentEventType.FulfillmentCancelled or
                FulfillmentEventType.ReceivingDiscrepancyReported or FulfillmentEventType.ReceivingDiscrepancyUnderReview or FulfillmentEventType.ReceivingDiscrepancyResolved;
            if (!preparation && !safe && !(returns && type == FulfillmentEventType.DeliveryReturnRecorded)) continue;
            result.Add(new($"fulfillment:{row.Id}", row.RequisitionId, "", type.ToString(), "Fulfillment", row.OccurredAtUtc,
                row.EmployeeId, Remarks: preparation ? row.Remarks : null, RelatedReference: preparation ? reference : null));
        }
        var records = await fulfillment.FulfillmentRecords.AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .Select(row => new { row.Id, row.RequisitionId, row.AcceptedAtUtc, row.AcceptedByEmployeeId, row.VerifiedAtUtc, row.VerifiedByEmployeeId, row.CompletedAtUtc }).ToArrayAsync(token);
        foreach (var row in records)
        {
            if (!raw.Any(item => item.RequisitionId == row.RequisitionId && item.EventType == FulfillmentEventType.FulfillmentAccepted))
                result.Add(new($"accepted:{row.Id}", row.RequisitionId, "", "FulfillmentAccepted", "Fulfillment", row.AcceptedAtUtc, row.AcceptedByEmployeeId));
            if (row.VerifiedAtUtc.HasValue && !raw.Any(item => item.RequisitionId == row.RequisitionId && item.EventType == FulfillmentEventType.ItemsVerified))
                result.Add(new($"verified:{row.Id}", row.RequisitionId, "", "ItemsVerified", "Fulfillment", row.VerifiedAtUtc.Value, row.VerifiedByEmployeeId));
            if (row.CompletedAtUtc.HasValue && !raw.Any(item => item.RequisitionId == row.RequisitionId && item.EventType == FulfillmentEventType.FulfillmentCompleted))
                result.Add(new($"completed:{row.Id}", row.RequisitionId, "", "FulfillmentCompleted", "Fulfillment", row.CompletedAtUtc.Value));
        }
        return result;
    }

    private static void Validate(RequisitionHistoryRequest request)
    {
        if (request.Page < 1 || request.PageSize is < 1 or > 100 || (long)(request.Page - 1) * request.PageSize > int.MaxValue)
            throw new ArgumentException("Page must be positive and page size must be between 1 and 100.");
        if (request.Search?.Length > 200 || request.Action?.Length > 100) throw new ArgumentException("Search or action is too long.");
        if (!string.IsNullOrEmpty(request.Status) && (!Enum.TryParse<RequisitionStatus>(request.Status, out var status) || !Enum.IsDefined(status) || request.Status != status.ToString()))
            throw new ArgumentException("Select a valid requisition status.");
        if (request.FromDate > request.ToDate) throw new ArgumentException("From date must not be after to date.");
    }
}
