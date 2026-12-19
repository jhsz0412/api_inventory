using Approvals.Domain.Entities;
using Approvals.Domain.Enums;
using Approvals.Infrastructure.Persistence;
using BuildingBlocks.Application.Security;
using Delivery.Infrastructure.Persistence;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;
using Fulfillment.Infrastructure.Persistence;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Planning.Domain.Entities;
using Planning.Infrastructure.Persistence;
using Requisitions.Application.DTOs;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.UnitTests.Requisitions;

public sealed class RequisitionHistoryTests : IAsyncDisposable
{
    private readonly RequisitionsDbContext _requisitions = new(Options<RequisitionsDbContext>());
    private readonly ApprovalsDbContext _approvals = new(Options<ApprovalsDbContext>());
    private readonly FulfillmentDbContext _fulfillment = new(Options<FulfillmentDbContext>());
    private readonly DeliveryDbContext _delivery = new(Options<DeliveryDbContext>());
    private readonly PlanningDbContext _planning = new(Options<PlanningDbContext>());
    private readonly FakeRequisitionOrganizationDirectory _organization = new();
    private readonly FakeRequisitionApprovalSummaryProvider _visibility = new();
    private readonly Guid _department = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();
    private readonly Guid _processing = Guid.NewGuid();
    private readonly Guid _employee = Guid.NewGuid();

    [Fact]
    public async Task DepartmentIncludesEveryCreatorAndExcludesOtherDepartmentsAndFilterOptions()
    {
        var first = await SeedAsync(); var second = await SeedAsync(); var hidden = await SeedAsync(_other);
        var result = await Query().GetAsync(new(), default);
        Assert.Equal(2, result.TotalCount);
        Assert.Contains(result.Items, row => row.RequisitionId == first.Id);
        Assert.Contains(result.Items, row => row.RequisitionId == second.Id);
        Assert.All(result.Requisitions, row => Assert.NotEqual(_employee, row.CreatorId));
        Assert.DoesNotContain(result.Creators, row => row.Id == hidden.RequestedByEmployeeId);
        Assert.DoesNotContain(result.FiscalYears, row => row.Id == hidden.FiscalYearId);
        Assert.Null(await Query().GetByIdAsync(hidden.Id, new(), default));
    }

    [Fact]
    public async Task GlobalReadIncludesAllDepartmentsWithoutMembership()
    {
        await SeedAsync(); await SeedAsync(_other);
        var result = await Query(null, ["data.global.read"]).GetAsync(new(), default);
        Assert.Equal(2, result.TotalCount);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task AssignedApproverReadsOnlySpecificAuthorizedHistory(bool noDepartment)
    {
        var assigned = await SeedAsync(_other); var hidden = await SeedAsync(_other);
        _visibility.AssignedApprovers.Add((assigned.Id, _employee));
        var query = noDepartment ? Query(null, []) : Query();
        Assert.NotNull(await query.GetByIdAsync(assigned.Id, new(), default));
        Assert.Null(await query.GetByIdAsync(hidden.Id, new(), default));
        Assert.Empty((await query.GetAsync(new(), default)).Items);
    }

    [Fact]
    public async Task MissingContextDeniesEvenWithAssignment()
    {
        var row = await SeedAsync(); _visibility.AssignedApprovers.Add((row.Id, _employee));
        Assert.Null(await Create(null).GetByIdAsync(row.Id, new(), default));
        Assert.Empty((await Create(null).GetAsync(new(), default)).Items);
    }

    [Fact]
    public async Task ProcessingHistoryExcludesUnrelatedPrivateDrafts()
    {
        var approved = await SeedAsync(_other, RequisitionStatus.Approved);
        var approval = new RequisitionApproval(approved.Id, _other, [(_employee, 1)]); approval.ApproveCurrentStep(_employee);
        _approvals.Add(approval); await _approvals.SaveChangesAsync();
        var recorded = await SeedAsync(_other, RequisitionStatus.Fulfilled); await RecordAsync(recorded);
        var hidden = await SeedAsync(_other);
        var result = await Query(_processing, ["fulfillment.read"]).GetAsync(new(), default);
        Assert.Contains(result.Items, row => row.RequisitionId == approved.Id);
        Assert.Contains(result.Items, row => row.RequisitionId == recorded.Id);
        Assert.DoesNotContain(result.Items, row => row.RequisitionId == hidden.Id);
        Assert.Null(await Query(_processing, ["fulfillment.read"]).GetByIdAsync(hidden.Id, new(), default));
        Assert.Empty((await Query(_processing, []).GetAsync(new(), default)).Items);
    }

    [Fact]
    public async Task ApprovalAuditPreservesActorStatusChangesAndRemarks()
    {
        var row = await SeedAsync();
        var actor = _organization.AddEmployee(_department, "ACT-1", "Audit", "Actor");
        var audit = new ApprovalAuditLog(actor, ApprovalAuditAction.StepApproved, requisitionId: row.Id,
            previousStatus: "Pending", newStatus: "Approved", comments: "Reviewed the supporting records.", sequenceOrder: 1);
        _approvals.Add(audit); await _approvals.SaveChangesAsync();
        var result = await Query().GetAsync(new() { Action = "StepApproved" }, default);
        var entry = Assert.Single(result.Items);
        Assert.Equal("Audit Actor", entry.Actor);
        Assert.Equal("Pending", entry.PreviousStatus); Assert.Equal("Approved", entry.NewStatus);
        Assert.Equal("Reviewed the supporting records.", entry.Remarks);
        Assert.Equal(row.RequisitionNumber, entry.RequisitionNumber);
    }

    [Fact]
    public async Task FiltersApplyToEventDatesAndCurrentRequisitionMetadataBeforePaging()
    {
        var wanted = await SeedAsync(status: RequisitionStatus.Approved); await SeedAsync();
        var audit = new ApprovalAuditLog(_employee, ApprovalAuditAction.ApprovalCompleted, requisitionId: wanted.Id);
        _approvals.Add(audit);
        var stamp = new DateTime(2026, 12, 15, 23, 59, 59, DateTimeKind.Utc);
        _approvals.Entry(audit).Property(row => row.OccurredAtUtc).CurrentValue = stamp;
        await _approvals.SaveChangesAsync();
        var result = await Query().GetAsync(new() { Search = $" {wanted.RequisitionNumber.ToLowerInvariant()} ", CreatorId = wanted.RequestedByEmployeeId,
            FiscalYearId = wanted.FiscalYearId, Status = "Approved", Action = "ApprovalCompleted", FromDate = new(2026, 12, 15), ToDate = new(2026, 12, 15), PageSize = 1 }, default);
        Assert.Equal(1, result.TotalCount); Assert.Equal(stamp, Assert.Single(result.Items).OccurredAtUtc);
        Assert.Equal(2, result.Creators.Count);
        var outside = await Query().GetAsync(new() { Action = "ApprovalCompleted", FromDate = new(2026, 12, 16) }, default);
        Assert.Empty(outside.Items);
    }

    [Theory]
    [InlineData("creator")] [InlineData("status")] [InlineData("year")] [InlineData("number")]
    public async Task EachRequisitionFilterIndependentlyNarrowsHistory(string filter)
    {
        var wanted = await SeedAsync(status: RequisitionStatus.Approved); await SeedAsync();
        var request = filter switch {
            "creator" => new RequisitionHistoryRequest { CreatorId = wanted.RequestedByEmployeeId },
            "status" => new RequisitionHistoryRequest { Status = "Approved" },
            "year" => new RequisitionHistoryRequest { FiscalYearId = wanted.FiscalYearId },
            _ => new RequisitionHistoryRequest { Search = wanted.RequisitionNumber }
        };
        Assert.Equal(wanted.Id, Assert.Single((await Query().GetAsync(request, default)).Items).RequisitionId);
    }

    [Fact]
    public async Task NewestFirstPaginationIsStableAcrossSourcesAndCountsEvents()
    {
        var row = await SeedAsync();
        var time = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (var index = 0; index < 4; index++)
        {
            var audit = new ApprovalAuditLog(_employee, ApprovalAuditAction.StepApproved, requisitionId: row.Id, sequenceOrder: index + 1);
            _approvals.Add(audit); _approvals.Entry(audit).Property(item => item.OccurredAtUtc).CurrentValue = time.AddMinutes(index);
        }
        await _approvals.SaveChangesAsync();
        var first = await Query().GetAsync(new() { PageSize = 2 }, default);
        var second = await Query().GetAsync(new() { Page = 2, PageSize = 2 }, default);
        Assert.Equal(5, first.TotalCount); Assert.Equal(5, second.TotalCount);
        Assert.Equal(time.AddMinutes(3), first.Items[0].OccurredAtUtc);
        Assert.True(first.Items[^1].OccurredAtUtc >= second.Items[0].OccurredAtUtc);
        Assert.Empty(first.Items.Select(item => item.Id).Intersect(second.Items.Select(item => item.Id)));
    }

    [Fact]
    public async Task CanonicalReferencesRemoveMirrorsAndRepeatedReadsNeverCreateAuditRecords()
    {
        var row = await SeedAsync(); var record = await RecordAsync(row);
        var issuance = await IssueAsync(row); var shipping = await ShipAsync(row, issuance.Id);
        var receipt = await ReceiveAsync(row, shipping.Id, issuance.Id);
        var discrepancy = await DiscrepancyAsync(row, shipping.Id);
        _fulfillment.AddRange(
            new FulfillmentEvent(record.Id, row.Id, FulfillmentEventType.InventoryIssued, _employee, referenceNumber: issuance.ClientRequestId!.Value.ToString("D")),
            new FulfillmentEvent(record.Id, row.Id, FulfillmentEventType.DeliveryCreated, _employee, referenceNumber: shipping.Id.ToString("D")),
            new FulfillmentEvent(record.Id, row.Id, FulfillmentEventType.ItemsReceived, _employee, referenceNumber: receipt.Id.ToString("D")),
            new FulfillmentEvent(record.Id, row.Id, FulfillmentEventType.ReceivingDiscrepancyReported, _employee, referenceNumber: discrepancy.Id.ToString("D")));
        await _fulfillment.SaveChangesAsync();
        var persisted = await _fulfillment.FulfillmentEvents.CountAsync();
        var detail = (await Query().GetByIdAsync(row.Id, new(), default))!;
        var repeated = (await Query().GetByIdAsync(row.Id, new(), default))!;
        Assert.Equal(detail.History.Items.Select(item => item.Id), repeated.History.Items.Select(item => item.Id));
        Assert.Equal(detail.History.Items.Count, detail.History.Items.Select(item => item.Id).Distinct().Count());
        Assert.Single(detail.History.Items, item => item.Action == "Received");
        Assert.Single(detail.History.Items, item => item.Action == "IssuanceRecorded");
        Assert.DoesNotContain(detail.History.Items, item => item.Action == "InventoryIssued");
        var entry = Assert.Single(detail.History.Items, item => item.Action == "ExceptionRecorded");
        Assert.Equal(discrepancy.Id, entry.ExceptionId); Assert.Equal("MissingQuantity", entry.ExceptionType);
        Assert.Equal(shipping.Id, entry.DeliveryId); Assert.Equal(shipping.DeliveryNumber, entry.DeliveryNumber);
        Assert.Equal(issuance.Id, entry.IssuanceId); Assert.Equal(issuance.IssuanceNumber, entry.IssuanceNumber);
        Assert.Equal(persisted, await _fulfillment.FulfillmentEvents.CountAsync());
        Assert.False(_fulfillment.ChangeTracker.HasChanges()); Assert.False(_requisitions.ChangeTracker.HasChanges());
        Assert.False(_approvals.ChangeTracker.HasChanges());
        Assert.Null(Assert.Single(detail.History.Items, item => item.Action == "DeliveryCreated").ActorEmployeeId);
    }

    [Fact]
    public async Task NormalDepartmentsCannotReadInternalPreparationEventsEvenWithFunctionalPermission()
    {
        var row = await SeedAsync(); var record = await RecordAsync(row);
        _fulfillment.Add(new FulfillmentEvent(record.Id, row.Id, FulfillmentEventType.ItemPicked, _employee, remarks: "Warehouse shelf detail"));
        _fulfillment.Add(new FulfillmentEvent(record.Id, row.Id, FulfillmentEventType.ItemsVerified, _employee, remarks: "Internal verification detail"));
        await _fulfillment.SaveChangesAsync();
        var normal = await Query(_department, ["fulfillment.read"]).GetAsync(new(), default);
        Assert.DoesNotContain(normal.Items, item => item.Action == "ItemPicked");
        Assert.Null(Assert.Single(normal.Items, item => item.Action == "ItemsVerified").Remarks);
        var operational = await Query(_processing, ["fulfillment.read"]).GetAsync(new(), default);
        Assert.Equal("Warehouse shelf detail", Assert.Single(operational.Items, item => item.Action == "ItemPicked").Remarks);
    }

    [Fact]
    public async Task ReturnHistoryRequiresExistingProcessingOrGlobalAndReturnReadPermissions()
    {
        var row = await SeedAsync(); await RecordAsync(row);
        var issuance = await IssueAsync(row); var shipping = await ShipAsync(row, issuance.Id);
        var warehouse = new RequisitionIssuanceReturn("RTR-202612-0001", row.Id, issuance.Id, Guid.NewGuid(), _employee, "Restocked");
        _requisitions.Add(warehouse); await _requisitions.SaveChangesAsync();
        var returned = new DeliveryReceivingReturn { RequisitionId = row.Id, DeliveryId = shipping.Id, DeliveryItemId = Guid.NewGuid(),
            IssuanceId = issuance.Id, RequestId = Guid.NewGuid(), QuantityReturned = 1, Reason = "Damaged", ProcessedByEmployeeId = _employee };
        returned.RecordStockReceipt(warehouse.Id, warehouse.ReferenceNumber);
        _fulfillment.Add(returned);
        var discrepancy = await DiscrepancyAsync(row, shipping.Id);
        discrepancy.StartReview(Guid.NewGuid(), _employee);
        discrepancy.Resolve(Guid.NewGuid(), _employee, "Returned", "Restocked", returned.Id);
        await _fulfillment.SaveChangesAsync();
        foreach (var query in new[] { Query(), Query(_department, ["requisitions.returns.read"]), Query(_processing, ["fulfillment.read"]) })
            Assert.DoesNotContain((await query.GetAsync(new(), default)).Items, item => item.Action.Contains("ReturnRecorded"));
        var visible = await Query(_processing, ["fulfillment.read", "requisitions.returns.read"]).GetAsync(new(), default);
        var entry = Assert.Single(visible.Items, item => item.Action == "DeliveryReturnRecorded");
        Assert.Equal(warehouse.ReferenceNumber, entry.RelatedReference); Assert.Equal(discrepancy.Id, entry.ExceptionId);
        Assert.Equal(shipping.DeliveryNumber, entry.DeliveryNumber); Assert.Equal(issuance.IssuanceNumber, entry.IssuanceNumber);
        Assert.DoesNotContain(visible.Items, item => item.Action == "WarehouseReturnRecorded");
        var global = await Query(null, ["data.global.read", "requisitions.returns.read"]).GetAsync(new(), default);
        Assert.Contains(global.Items, item => item.Action == "DeliveryReturnRecorded");
    }

    [Fact]
    public async Task ApproverAssignmentDoesNotGrantAnotherProcessingDepartmentsInternalEvents()
    {
        var row = await SeedAsync(_other); var record = await RecordAsync(row);
        _fulfillment.Entry(record).Property(item => item.ProcessingDepartmentId).CurrentValue = Guid.NewGuid();
        _fulfillment.Add(new FulfillmentEvent(record.Id, row.Id, FulfillmentEventType.ItemPicked, _employee, remarks: "Private preparation detail"));
        await _fulfillment.SaveChangesAsync();
        _visibility.AssignedApprovers.Add((row.Id, _employee));
        var detail = await Query(_processing, ["fulfillment.read", "requisitions.returns.read"]).GetByIdAsync(row.Id, new(), default);
        Assert.NotNull(detail);
        Assert.DoesNotContain(detail.History.Items, item => item.Action == "ItemPicked");
    }

    [Fact]
    public async Task MissingDocumentReferencesDoNotSuppressLegacyFulfillmentEvents()
    {
        var row = await SeedAsync(); var record = await RecordAsync(row);
        _fulfillment.Add(new FulfillmentEvent(record.Id, row.Id, FulfillmentEventType.InventoryIssued, _employee));
        var issue = await IssueAsync(row);
        _requisitions.Entry(issue).Property(item => item.ClientRequestId).CurrentValue = null;
        await _requisitions.SaveChangesAsync(); await _fulfillment.SaveChangesAsync();
        Assert.Contains((await Query().GetAsync(new(), default)).Items, item => item.Action == "InventoryIssued");
    }

    [Theory]
    [InlineData("Get")] [InlineData("GetById")]
    public void HistoryEndpointsRequireReadPermissionAndExposeNoMutationVerbs(string name)
    {
        var method = typeof(global::Requisitions.Presentation.Controllers.RequisitionHistoryController).GetMethod(name)!;
        var authorization = Assert.Single(method.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true));
        Assert.Equal("permission:requisitions.read", ((Microsoft.AspNetCore.Authorization.AuthorizeAttribute)authorization).Policy);
        Assert.Single(method.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.HttpGetAttribute), true));
        Assert.Empty(method.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.HttpPostAttribute), true));
    }

    [Theory]
    [InlineData(0, 25)] [InlineData(1, 101)] [InlineData(int.MaxValue, 100)]
    public async Task InvalidPaginationIsRejected(int page, int size) =>
        await Assert.ThrowsAsync<ArgumentException>(() => Query().GetAsync(new() { Page = page, PageSize = size }, default));

    [Fact]
    public async Task ReversedDatesAreRejected() => await Assert.ThrowsAsync<ArgumentException>(() => Query().GetAsync(new() { FromDate = new(2026, 12, 18), ToDate = new(2026, 12, 1) }, default));

    private RequisitionHistoryQuery Query() => Query(_department, []);
    private RequisitionHistoryQuery Query(Guid? department, string[] permissions) => Create(new(Guid.NewGuid(), _employee, department, permissions));
    private RequisitionHistoryQuery Create(AccessContext? access) => new(_requisitions, _approvals, _fulfillment, _delivery, _planning,
        _organization, _visibility, new FakeProcessingDepartmentDirectory(_processing), new FakeAccessContextProvider(access));
    private async Task<Requisition> SeedAsync(Guid? department = null, RequisitionStatus status = RequisitionStatus.Draft)
    {
        var owner = department ?? _department;
        var creator = _organization.AddEmployee(owner, $"EMP-{Guid.NewGuid():N}", "Department", "Colleague");
        var year = new FiscalYear($"FY-{await _requisitions.Requisitions.CountAsync()}", "Fiscal year", new(2026, 1, 1), new(2026, 12, 31));
        _planning.Add(year); await _planning.SaveChangesAsync();
        var row = new Requisition(creator, owner, year.Id, "Historical requisition");
        row.AssignRequisitionNumber($"CS-26-12-{await _requisitions.Requisitions.CountAsync() + 1:D3}");
        row.AddItem(new(row.Id, Guid.NewGuid(), Guid.NewGuid(), 10, 1));
        _requisitions.Add(row); _requisitions.Entry(row).Property(item => item.Status).CurrentValue = status;
        await _requisitions.SaveChangesAsync(); return row;
    }
    private async Task<FulfillmentRecord> RecordAsync(Requisition row)
    {
        var record = new FulfillmentRecord(row.Id, row.RequisitionNumber, row.DepartmentId, row.RequestedByEmployeeId, _processing,
            DateTime.UtcNow, _employee, row.Items.Select(item => (item.Id, item.InventoryItemId, item.QuantityRequested)));
        _fulfillment.Add(record); await _fulfillment.SaveChangesAsync(); return record;
    }
    private async Task<RequisitionIssuance> IssueAsync(Requisition row)
    {
        var document = new RequisitionIssuance("ISS-202612-0001", row.Id, _employee, Guid.NewGuid());
        document.AddItem(new(document.Id, row.Items.First().Id, row.Items.First().InventoryItemId, Guid.NewGuid(), 5)); document.MarkIssued();
        _requisitions.Add(document); await _requisitions.SaveChangesAsync(); return document;
    }
    private async Task<global::Delivery.Domain.Entities.Delivery> ShipAsync(Requisition row, Guid issuanceId)
    {
        var document = new global::Delivery.Domain.Entities.Delivery("DEL-0001", row.Id, _employee); document.LinkToIssuance(issuanceId);
        document.AddItem(new(row.Items.First().InventoryItemId, Guid.NewGuid(), 5)); document.MarkReadyForDispatch(_employee); document.Dispatch(_employee);
        _delivery.Add(document); await _delivery.SaveChangesAsync(); return document;
    }
    private async Task<DeliveryReceipt> ReceiveAsync(Requisition row, Guid deliveryId, Guid issuanceId)
    {
        var receipt = new DeliveryReceipt { RequisitionId = row.Id, DeliveryId = deliveryId, IssuanceId = issuanceId,
            RequestId = Guid.NewGuid(), RecordedByEmployeeId = _employee, ReceivedByEmployeeId = row.RequestedByEmployeeId,
            ReceiverDepartmentId = row.DepartmentId, ReceiverName = "Receiver", ReceiverDepartment = "Department",
            PreviousStatus = "AwaitingReceiving", NewStatus = "PartiallyReceived", Remarks = "Three units received." };
        _fulfillment.Add(receipt); await _fulfillment.SaveChangesAsync(); return receipt;
    }
    private async Task<DeliveryReceivingException> DiscrepancyAsync(Requisition row, Guid deliveryId)
    {
        var item = new DeliveryReceivingException { RequisitionId = row.Id, DeliveryId = deliveryId, DeliveryItemId = Guid.NewGuid(),
            RequestId = Guid.NewGuid(), Type = ReceivingDiscrepancyType.MissingQuantity, ExpectedQuantity = 5,
            ReceivedQuantity = 3, DiscrepancyQuantity = 2, Description = "Two units missing", RecordedByEmployeeId = _employee };
        _fulfillment.Add(item); await _fulfillment.SaveChangesAsync(); return item;
    }
    private static DbContextOptions<T> Options<T>() where T : DbContext => new DbContextOptionsBuilder<T>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    public async ValueTask DisposeAsync()
    {
        await _requisitions.DisposeAsync(); await _approvals.DisposeAsync(); await _fulfillment.DisposeAsync(); await _delivery.DisposeAsync(); await _planning.DisposeAsync();
    }
}
