using Approvals.Domain.Enums;
using Approvals.Infrastructure.Persistence;
using BuildingBlocks.Application.Security;
using Delivery.Domain.Enums;
using Delivery.Infrastructure.Persistence;
using Fulfillment.Application.Interfaces;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;
using Fulfillment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.Api.Integrations;

// Like Overview, the host coordinates module-owned reads. This query never
// invokes workflow operations or writes history. Only compact projections are
// combined before sorting derived activity/stage values and applying pagination.
public sealed class RequisitionTrackingQuery(
    RequisitionsDbContext requisitions,
    ApprovalsDbContext approvals,
    FulfillmentDbContext fulfillment,
    DeliveryDbContext delivery,
    IRequisitionOrganizationDirectory organization,
    IRequisitionApprovalSummaryProvider approvalVisibility,
    IProcessingDepartmentDirectory processingDepartments,
    IReceivingRepository receiving,
    IAccessContextProvider accessContext) : IRequisitionTrackingQuery
{
    private static readonly string[] Stages = ["Draft", "ApprovalInProgress", "Approved", "Fulfillment",
        "Issued", "Dispatching", "AwaitingReceiving", "Receiving", "Exception", "Completed", "OnHold", "Rejected", "Cancelled"];

    public async Task<RequisitionTrackingResponse> GetAsync(RequisitionTrackingRequest request, CancellationToken cancellationToken)
    {
        Validate(request);
        var access = await accessContext.GetAsync(cancellationToken);
        var source = await ScopeAsync(access, null, cancellationToken);
        var term = request.Search?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(term)) source = source.Where(row => row.RequisitionNumber.ToLower().Contains(term));
        if (!string.IsNullOrEmpty(request.Status))
        {
            var status = Enum.Parse<RequisitionStatus>(request.Status);
            source = source.Where(row => row.Status == status);
        }
        var rows = await LoadAsync(source, cancellationToken);
        if (!string.IsNullOrEmpty(request.Progress)) rows = rows.Where(row => row.LifecycleStage == request.Progress).ToArray();
        var sorted = request.SortBy == "submittedAt"
            ? (request.Descending ? rows.OrderBy(row => row.SubmittedAtUtc == null).ThenByDescending(row => row.SubmittedAtUtc)
                : rows.OrderBy(row => row.SubmittedAtUtc == null).ThenBy(row => row.SubmittedAtUtc))
            : (request.Descending ? rows.OrderByDescending(row => row.LastActivityAtUtc) : rows.OrderBy(row => row.LastActivityAtUtc));
        var page = sorted.ThenBy(row => row.Id).Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToArray();
        return new(await LabelAsync(page, cancellationToken), rows.Count, request.Page, request.PageSize);
    }

    public async Task<RequisitionTrackingDetailResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var access = await accessContext.GetAsync(cancellationToken);
        var source = await ScopeAsync(access, id, cancellationToken);
        var row = (await LoadAsync(source, cancellationToken)).SingleOrDefault();
        if (row is null) return null;
        var labeled = (await LabelAsync([row], cancellationToken)).Single();
        return new(labeled, await TimelineAsync(labeled, cancellationToken));
    }

    private async Task<IQueryable<Requisition>> ScopeAsync(AccessContext? access, Guid? id, CancellationToken token)
    {
        var query = requisitions.Requisitions.AsNoTracking();
        if (id is Guid requisitionId) query = query.Where(row => row.Id == requisitionId);
        if (access is null) return query.Where(_ => false);
        if (access.HasGlobalAccess) return query;
        // Assignment grants one detail read, never department-wide tracking.
        var assigned = id is Guid assignedId &&
            await approvalVisibility.IsAssignedApproverAsync(assignedId, access.EmployeeId, token);
        if (assigned) return query;
        if (access.DepartmentId is not Guid departmentId) return query.Where(_ => false);
        var processing = access.HasPermission("fulfillment.read") &&
            departmentId == await processingDepartments.GetProcessingDepartmentIdAsync(token);
        if (!processing) return query.Where(row => row.DepartmentId == departmentId);
        // Same eligibility as the existing processing overview: completed final
        // approval or a record assigned to this processing department, not drafts.
        var recordIds = await fulfillment.FulfillmentRecords.AsNoTracking()
            .Where(row => row.ProcessingDepartmentId == departmentId).Select(row => row.RequisitionId).ToArrayAsync(token);
        var approvedIds = await approvals.RequisitionApprovals.AsNoTracking()
            .Where(row => row.IsCompleted && !row.IsRejected && row.CompletedAtUtc != null)
            .Select(row => row.RequisitionId).ToArrayAsync(token);
        return query.Where(row => (id.HasValue && row.DepartmentId == departmentId) || recordIds.Contains(row.Id) ||
            (approvedIds.Contains(row.Id) && row.Items.Any() &&
             (row.Status == RequisitionStatus.Approved || row.Status == RequisitionStatus.FulfillmentInProgress)));
    }

    private async Task<IReadOnlyList<RequisitionTrackingItem>> LoadAsync(IQueryable<Requisition> source, CancellationToken token)
    {
        var seeds = await source.Select(row => new
        {
            row.Id, row.RequisitionNumber, row.RequestedByEmployeeId, row.DepartmentId, row.Status, row.RequestedAtUtc,
            Requested = row.Items.Sum(item => (decimal?)item.QuantityRequested) ?? 0,
            LegacyIssued = row.Items.Sum(item => (decimal?)item.FulfilledQuantity) ?? 0
        }).ToArrayAsync(token);
        if (seeds.Length == 0) return [];
        var ids = seeds.Select(row => row.Id).ToArray();
        var approvalRows = await approvals.RequisitionApprovals.AsNoTracking()
            .Where(row => ids.Contains(row.RequisitionId) && !row.IsCancelled)
            .Select(row => new
            {
                row.RequisitionId, row.IsCompleted, row.IsRejected, row.StartedAtUtc, row.CompletedAtUtc,
                Step = row.Steps.Where(step => step.Status == ApprovalStepStatus.Pending)
                    .OrderBy(step => step.SequenceOrder).Select(step => (int?)step.SequenceOrder).FirstOrDefault()
            }).ToDictionaryAsync(row => row.RequisitionId, token);
        var auditDates = await approvals.ApprovalAuditLogs.AsNoTracking()
            .Where(row => row.RequisitionId.HasValue && ids.Contains(row.RequisitionId.Value))
            .GroupBy(row => row.RequisitionId!.Value)
            .Select(group => new { Id = group.Key, Last = group.Max(row => row.OccurredAtUtc),
                Submitted = group.Where(row => row.Action == ApprovalAuditAction.ApprovalStarted).Min(row => (DateTime?)row.OccurredAtUtc) })
            .ToDictionaryAsync(row => row.Id, token);
        var progress = await fulfillment.FulfillmentRecords.AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .Select(row => new { row.RequisitionId, row.Status, row.UpdatedAtUtc,
                Approved = row.Items.Sum(item => (decimal?)item.ApprovedQuantity) ?? 0 })
            .ToDictionaryAsync(row => row.RequisitionId, token);
        var deliveries = await delivery.Deliveries.AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .Select(row => new { row.RequisitionId, row.Status, row.CreatedAtUtc, row.ReadyForDispatchAtUtc, row.DispatchedAtUtc,
                Quantity = row.Items.Sum(item => (decimal?)item.QuantityPrepared) ?? 0 }).ToArrayAsync(token);
        var deliveryLookup = deliveries.ToLookup(row => row.RequisitionId);
        var receipts = await fulfillment.Set<DeliveryReceipt>().AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .GroupBy(row => row.RequisitionId)
            .Select(group => new { Id = group.Key, Last = group.Max(row => row.ReceivedAtUtc),
                Quantity = group.Sum(row => row.Lines.Sum(line => (decimal?)line.QuantityReceived) ?? 0) })
            .ToDictionaryAsync(row => row.Id, token);
        var exceptions = await fulfillment.Set<DeliveryReceivingException>().AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .Select(row => new { row.RequisitionId, row.Status, row.RecordedAtUtc, row.ReviewedAtUtc, row.ResolvedAtUtc }).ToArrayAsync(token);
        var exceptionLookup = exceptions.ToLookup(row => row.RequisitionId);
        var issuanceRows = await requisitions.RequisitionIssuances.AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .Select(row => new { row.RequisitionId, row.Status, row.UpdatedAtUtc,
                Quantity = row.Items.Sum(item => (decimal?)item.QuantityIssued) ?? 0 }).ToArrayAsync(token);
        var issuanceLookup = issuanceRows.ToLookup(row => row.RequisitionId);
        var eventDates = await fulfillment.FulfillmentEvents.AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .GroupBy(row => row.RequisitionId).Select(group => new { Id = group.Key, Last = group.Max(row => row.OccurredAtUtc) })
            .ToDictionaryAsync(row => row.Id, row => row.Last, token);
        var returnDates = await fulfillment.Set<DeliveryReceivingReturn>().AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .GroupBy(row => row.RequisitionId).Select(group => new { Id = group.Key, Last = group.Max(row => row.ReturnedAtUtc) })
            .ToDictionaryAsync(row => row.Id, row => row.Last, token);

        return seeds.Select(seed =>
        {
            var approval = approvalRows.GetValueOrDefault(seed.Id);
            var record = progress.GetValueOrDefault(seed.Id);
            var shipping = deliveryLookup[seed.Id].ToArray();
            var dispatched = shipping.Where(row => row.Status == DeliveryStatus.Dispatched).Sum(row => row.Quantity);
            var received = receipts.GetValueOrDefault(seed.Id)?.Quantity ?? 0;
            var approved = record?.Approved ?? (approval is { IsCompleted: true, IsRejected: false } ||
                seed.Status is RequisitionStatus.Approved or RequisitionStatus.FulfillmentInProgress or RequisitionStatus.Fulfilled ? seed.Requested : 0);
            var documents = issuanceLookup[seed.Id].ToArray();
            var issued = documents.Length == 0 ? seed.LegacyIssued : documents.Where(row => row.Status == RequisitionIssuanceStatus.Issued).Sum(row => row.Quantity);
            var outstanding = Math.Max(0, approved - received);
            var hasException = exceptionLookup[seed.Id].Any(row => row.Status != ReceivingExceptionStatus.Resolved);
            var approvalStatus = approval is null ? "NotStarted" : approval.IsRejected ? "Rejected" : approval.IsCompleted ? "Approved" : "InProgress";
            var deliveryStatus = shipping.Length == 0 ? "NotStarted" : shipping.All(row => row.Status == DeliveryStatus.Cancelled) ? "Cancelled" :
                shipping.Any(row => row.Status == DeliveryStatus.Dispatched) && shipping.Any(row => row.Status is DeliveryStatus.Preparing or DeliveryStatus.ReadyForDispatch) ? "InProgress" :
                shipping.Any(row => row.Status == DeliveryStatus.ReadyForDispatch) ? "ReadyForDispatch" :
                shipping.Any(row => row.Status == DeliveryStatus.Preparing) ? "Preparing" : "Dispatched";
            var receivingStatus = dispatched == 0 ? "NotDispatched" : received == 0 ? "AwaitingReceiving" : received < dispatched ? "PartiallyReceived" : "Received";
            var stage = seed.Status == RequisitionStatus.Cancelled ? "Cancelled" : seed.Status == RequisitionStatus.Rejected ? "Rejected" :
                record?.Status == FulfillmentStatus.Cancelled ? "Cancelled" : record?.Status == FulfillmentStatus.OnHold ? "OnHold" :
                hasException ? "Exception" : approved > 0 && outstanding == 0 && dispatched > 0 ? "Completed" :
                received > 0 ? "Receiving" : dispatched > 0 ? "AwaitingReceiving" :
                deliveryStatus is "Preparing" or "ReadyForDispatch" or "InProgress" ? "Dispatching" : issued > 0 ? "Issued" :
                record is not null || seed.Status == RequisitionStatus.FulfillmentInProgress ? "Fulfillment" :
                approved > 0 ? "Approved" : seed.Status == RequisitionStatus.Submitted ? "ApprovalInProgress" : "Draft";
            var dates = new List<DateTime> { seed.RequestedAtUtc };
            if (approval is not null) { dates.Add(approval.StartedAtUtc); if (approval.CompletedAtUtc.HasValue) dates.Add(approval.CompletedAtUtc.Value); }
            if (record is not null) dates.Add(record.UpdatedAtUtc);
            if (auditDates.TryGetValue(seed.Id, out var audit)) dates.Add(audit.Last);
            if (receipts.TryGetValue(seed.Id, out var receipt)) dates.Add(receipt.Last);
            if (eventDates.TryGetValue(seed.Id, out var activity)) dates.Add(activity);
            if (returnDates.TryGetValue(seed.Id, out var returned)) dates.Add(returned);
            dates.AddRange(shipping.SelectMany(row => new[] { row.CreatedAtUtc, row.ReadyForDispatchAtUtc ?? row.CreatedAtUtc, row.DispatchedAtUtc ?? row.CreatedAtUtc }));
            dates.AddRange(exceptionLookup[seed.Id].SelectMany(row => new[] { row.RecordedAtUtc, row.ReviewedAtUtc ?? row.RecordedAtUtc, row.ResolvedAtUtc ?? row.RecordedAtUtc }));
            dates.AddRange(documents.Select(row => row.UpdatedAtUtc));
            return new RequisitionTrackingItem(seed.Id, seed.RequisitionNumber, seed.RequestedByEmployeeId, null, seed.DepartmentId, null,
                seed.Status.ToString(), approvalStatus, approvalStatus == "InProgress" ? approval?.Step : null,
                audit?.Submitted ?? approval?.StartedAtUtc, approvalStatus == "Approved" ? approval?.CompletedAtUtc : null,
                record?.Status.ToString(), approved, issued, dispatched, received, outstanding, deliveryStatus, receivingStatus,
                hasException, dates.Max(), stage);
        }).ToArray();
    }

    private async Task<IReadOnlyList<RequisitionTrackingItem>> LabelAsync(IReadOnlyCollection<RequisitionTrackingItem> rows, CancellationToken token)
    {
        if (rows.Count == 0) return [];
        var people = await organization.GetEmployeesAsync(rows.Select(row => row.CreatorId).Distinct().ToArray(), token);
        var departments = await organization.GetDepartmentsAsync(rows.Select(row => row.DepartmentId).Distinct().ToArray(), token);
        return rows.Select(row => row with { Creator = people.GetValueOrDefault(row.CreatorId)?.DisplayName,
            Department = departments.GetValueOrDefault(row.DepartmentId)?.Name }).ToArray();
    }

    private async Task<IReadOnlyList<RequisitionTrackingEvent>> TimelineAsync(RequisitionTrackingItem row, CancellationToken token)
    {
        var id = row.Id;
        var events = new List<RequisitionTrackingEvent>();
        var created = await requisitions.Requisitions.AsNoTracking().Where(item => item.Id == id).Select(item => item.RequestedAtUtc).SingleAsync(token);
        events.Add(new($"created:{id}", "Created", created, "Requisitions", row.RequisitionNumber));
        if (row.SubmittedAtUtc is DateTime submitted) events.Add(new($"submitted:{id}", "Submitted", submitted, "Approvals"));
        var audit = await approvals.ApprovalAuditLogs.AsNoTracking().Where(item => item.RequisitionId == id)
            .Select(item => new { item.Id, item.Action, item.SequenceOrder, item.OccurredAtUtc }).ToArrayAsync(token);
        foreach (var item in audit)
        {
            var type = item.Action switch { ApprovalAuditAction.StepApproved => "ApprovalDecisionApproved", ApprovalAuditAction.StepRejected => "ApprovalDecisionRejected",
                ApprovalAuditAction.ApprovalCompleted => "Approved", ApprovalAuditAction.ApprovalRejected => "Rejected",
                ApprovalAuditAction.ApprovalReturned => "Returned", ApprovalAuditAction.ApprovalCancelled => "Cancelled", _ => null };
            if (type is not null) events.Add(new($"approval:{item.Id}", type, item.OccurredAtUtc, "Approvals"));
        }
        // Persisted step timestamps cover older approvals without audit rows.
        var steps = await approvals.RequisitionApprovals.AsNoTracking().Where(item => item.RequisitionId == id)
            .SelectMany(item => item.Steps).Where(item => item.ActedAtUtc != null)
            .Select(item => new { item.Id, item.SequenceOrder, item.Status, item.ActedAtUtc }).ToArrayAsync(token);
        foreach (var step in steps)
        {
            var action = step.Status switch
            {
                ApprovalStepStatus.Approved => ApprovalAuditAction.StepApproved,
                ApprovalStepStatus.Returned => ApprovalAuditAction.ApprovalReturned,
                _ => ApprovalAuditAction.StepRejected
            };
            if (!audit.Any(item => item.Action == action && item.SequenceOrder == step.SequenceOrder))
                {
                var type = action switch
                {
                    ApprovalAuditAction.StepApproved => "ApprovalDecisionApproved",
                    ApprovalAuditAction.ApprovalReturned => "Returned",
                    _ => "ApprovalDecisionRejected"
                };
                events.Add(new($"step:{step.Id}", type, step.ActedAtUtc!.Value, "Approvals"));
            }
        }
        if (row.FinalApprovedAtUtc is DateTime approved && !events.Any(item => item.EventType == "Approved")) events.Add(new($"approved:{id}", "Approved", approved, "Approvals"));
        var approvalRecord = await approvals.RequisitionApprovals.AsNoTracking().Where(item => item.RequisitionId == id && !item.IsCancelled)
            .Select(item => new { item.IsRejected, item.CompletedAtUtc }).SingleOrDefaultAsync(token);
        if (approvalRecord is { IsRejected: true, CompletedAtUtc: not null } && !events.Any(item => item.EventType == "Rejected"))
            events.Add(new($"rejected:{id}", "Rejected", approvalRecord.CompletedAtUtc.Value, "Approvals"));
        var record = await fulfillment.FulfillmentRecords.AsNoTracking().Where(item => item.RequisitionId == id)
            .Select(item => new { item.Id, item.AcceptedAtUtc, item.VerifiedAtUtc, item.CompletedAtUtc }).SingleOrDefaultAsync(token);
        var persistedEvents = await fulfillment.FulfillmentEvents.AsNoTracking().Where(item => item.RequisitionId == id)
            .Select(item => new { item.Id, item.EventType, item.OccurredAtUtc }).ToArrayAsync(token);
        foreach (var item in persistedEvents)
        {
            var type = item.EventType switch { FulfillmentEventType.ItemsVerified => "PreparationCompleted", FulfillmentEventType.FulfillmentAccepted => "FulfillmentAccepted",
                FulfillmentEventType.FulfillmentCompleted => "Completed", FulfillmentEventType.FulfillmentPlacedOnHold => "OnHold",
                FulfillmentEventType.FulfillmentResumed => "Resumed", FulfillmentEventType.FulfillmentCancelled => "FulfillmentCancelled", _ => null };
            if (type is not null) events.Add(new($"fulfillment:{item.Id}", type, item.OccurredAtUtc, "Fulfillment"));
        }
        if (record is not null)
        {
            if (!events.Any(item => item.EventType == "FulfillmentAccepted")) events.Add(new($"accepted:{record.Id}", "FulfillmentAccepted", record.AcceptedAtUtc, "Fulfillment"));
            if (record.VerifiedAtUtc is DateTime verified && !events.Any(item => item.EventType == "PreparationCompleted")) events.Add(new($"verified:{record.Id}", "PreparationCompleted", verified, "Fulfillment"));
            if (record.CompletedAtUtc is DateTime completed && !events.Any(item => item.EventType == "Completed")) events.Add(new($"completed:{record.Id}", "Completed", completed, "Fulfillment"));
        }
        var documents = await requisitions.RequisitionIssuances.AsNoTracking().Where(item => item.RequisitionId == id && item.Status != RequisitionIssuanceStatus.Draft)
            .Select(item => new { item.Id, item.IssuanceNumber, item.IssuedAtUtc }).ToArrayAsync(token);
        events.AddRange(documents.Select(item => new RequisitionTrackingEvent($"issuance:{item.Id}", "IssuanceRecorded", item.IssuedAtUtc, "Requisitions", item.IssuanceNumber)));
        var shipping = await delivery.Deliveries.AsNoTracking().Where(item => item.RequisitionId == id)
            .Select(item => new { item.Id, item.DeliveryNumber, item.CreatedAtUtc, item.DispatchedAtUtc }).ToArrayAsync(token);
        foreach (var item in shipping)
        {
            events.Add(new($"delivery:{item.Id}", "DeliveryCreated", item.CreatedAtUtc, "Delivery", item.DeliveryNumber));
            if (item.DispatchedAtUtc is DateTime dispatched) events.Add(new($"dispatch:{item.Id}", "Dispatched", dispatched, "Delivery", item.DeliveryNumber));
        }
        var ledger = await receiving.GetAsync([id], token);
        events.AddRange(ledger.Receipts.Select(item => new RequisitionTrackingEvent($"receipt:{item.Id}", "Received", item.ReceivedAtUtc, "Receiving")));
        foreach (var item in ledger.Exceptions)
        {
            events.Add(new($"exception:{item.Id}", "ExceptionRecorded", item.RecordedAtUtc, "Receiving"));
            if (item.ResolvedAtUtc is DateTime resolved) events.Add(new($"resolved:{item.Id}", "ExceptionResolved", resolved, "Receiving"));
        }
        events.AddRange(ledger.Returns.Select(item => new RequisitionTrackingEvent($"return:{item.Id}", "ReturnRecorded", item.ReturnedAtUtc, "Receiving")));
        return events.OrderBy(item => item.OccurredAtUtc).ThenBy(item => item.Id, StringComparer.Ordinal).ToArray();
    }

    private static void Validate(RequisitionTrackingRequest request)
    {
        if (request.Page < 1 || request.PageSize is < 1 or > 100 || (long)(request.Page - 1) * request.PageSize > int.MaxValue)
            throw new ArgumentException("Page must be positive and page size must be between 1 and 100.");
        if (request.Search?.Length > 200) throw new ArgumentException("Search cannot exceed 200 characters.");
        if (!string.IsNullOrEmpty(request.Status) && (!Enum.TryParse<RequisitionStatus>(request.Status, out var status) || !Enum.IsDefined(status) || request.Status != status.ToString()))
            throw new ArgumentException("Select a valid requisition status.");
        if (!string.IsNullOrEmpty(request.Progress) && !Stages.Contains(request.Progress)) throw new ArgumentException("Select a valid lifecycle stage.");
        if (request.SortBy is not ("latestActivity" or "submittedAt")) throw new ArgumentException("Select a valid date sort.");
    }
}
