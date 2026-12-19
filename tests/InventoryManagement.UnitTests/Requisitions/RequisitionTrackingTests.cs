using Approvals.Domain.Entities;
using Approvals.Domain.Enums;
using Approvals.Infrastructure.Persistence;
using BuildingBlocks.Application.Security;
using Delivery.Infrastructure.Persistence;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;
using Fulfillment.Infrastructure.Persistence;
using Fulfillment.Infrastructure.Persistence.Repositories;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.DTOs;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.UnitTests.Requisitions;

public sealed class RequisitionTrackingTests : IAsyncDisposable
{
    private readonly RequisitionsDbContext _requisitions = new(Options<RequisitionsDbContext>());
    private readonly ApprovalsDbContext _approvals = new(Options<ApprovalsDbContext>());
    private readonly FulfillmentDbContext _fulfillment = new(Options<FulfillmentDbContext>());
    private readonly DeliveryDbContext _delivery = new(Options<DeliveryDbContext>());
    private readonly FakeRequisitionOrganizationDirectory _organization = new();
    private readonly FakeRequisitionApprovalSummaryProvider _visibility = new();
    private readonly Guid _department = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();
    private readonly Guid _processing = Guid.NewGuid();
    private readonly Guid _employee = Guid.NewGuid();

    [Fact]
    public async Task DepartmentTracksColleaguesWithoutExposingOtherDepartments()
    {
        var first = await SeedAsync();
        var second = await SeedAsync();
        var hidden = await SeedAsync(_other);
        var result = await Query().GetAsync(new(), default);
        Assert.Equal(2, result.TotalCount);
        Assert.Contains(result.Items, row => row.Id == first.Id && row.Creator == "Department Colleague");
        Assert.Contains(result.Items, row => row.Id == second.Id);
        Assert.All(result.Items, row => Assert.NotEqual(_employee, row.CreatorId));
        Assert.Null(await Query().GetByIdAsync(hidden.Id, default));
        Assert.DoesNotContain(result.Items, row => row.Id == hidden.Id);
    }

    [Fact]
    public async Task GlobalReadIncludesEveryDepartmentWithoutDepartmentMembership()
    {
        await SeedAsync(); await SeedAsync(_other);
        var result = await Query(null, ["data.global.read"]).GetAsync(new(), default);
        Assert.Equal(2, result.TotalCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AssignedApproverMayReadOnlyTheirSpecificCrossDepartmentTracking(bool withoutDepartment)
    {
        var assigned = await SeedAsync(_other);
        var hidden = await SeedAsync(_other);
        _visibility.AssignedApprovers.Add((assigned.Id, _employee));
        var query = withoutDepartment ? Query(null, []) : Query();
        Assert.NotNull(await query.GetByIdAsync(assigned.Id, default));
        Assert.Null(await query.GetByIdAsync(hidden.Id, default));
        Assert.Empty((await query.GetAsync(new(), default)).Items);
    }

    [Fact]
    public async Task MissingContextDeniesEvenWhenApproverAssignmentExists()
    {
        var row = await SeedAsync();
        _visibility.AssignedApprovers.Add((row.Id, _employee));
        var query = Create(null);
        Assert.Empty((await query.GetAsync(new(), default)).Items);
        Assert.Null(await query.GetByIdAsync(row.Id, default));
    }

    [Fact]
    public async Task ProcessingScopeIncludesEligibleApprovalsAndAssignedRecordsButNotPrivateDrafts()
    {
        var approved = await SeedAsync(_other, RequisitionStatus.Approved);
        await ApprovalAsync(approved, completed: true);
        var recorded = await SeedAsync(_other, RequisitionStatus.Fulfilled);
        await FulfillmentAsync(recorded);
        var hidden = await SeedAsync(_other);
        await SeedAsync(_other, RequisitionStatus.Approved); // no completed approval
        var result = await Query(_processing, ["fulfillment.read"]).GetAsync(new(), default);
        Assert.Equal(2, result.TotalCount);
        Assert.Contains(result.Items, row => row.Id == approved.Id);
        Assert.Contains(result.Items, row => row.Id == recorded.Id);
        Assert.Null(await Query(_processing, ["fulfillment.read"]).GetByIdAsync(hidden.Id, default));
        Assert.Empty((await Query(_processing, []).GetAsync(new(), default)).Items);
    }

    [Fact]
    public async Task QuantitiesCountIssuedDocumentsDispatchedDeliveriesAndReceiptsExactlyOnce()
    {
        var row = await SeedAsync(status: RequisitionStatus.Approved);
        await ApprovalAsync(row, completed: true);
        await FulfillmentAsync(row);
        await IssuanceAsync(row, 5);
        await IssuanceAsync(row, 3);
        await IssuanceAsync(row, 99, cancelled: true);
        var first = await DeliveryAsync(row, 5, dispatched: true);
        var second = await DeliveryAsync(row, 1, dispatched: true);
        await DeliveryAsync(row, 99, dispatched: false);
        await ReceiptAsync(row, first.Id, 2);
        await ReceiptAsync(row, second.Id, 1);
        var tracked = (await Query().GetByIdAsync(row.Id, default))!.Requisition;
        Assert.Equal(10, tracked.ApprovedQuantity);
        Assert.Equal(8, tracked.IssuedQuantity);
        Assert.Equal(6, tracked.DispatchedQuantity);
        Assert.Equal(3, tracked.ReceivedQuantity);
        Assert.Equal(7, tracked.OutstandingQuantity);
        Assert.Equal("PartiallyReceived", tracked.ReceivingStatus);
        Assert.Equal("InProgress", tracked.DeliveryStatus);
        Assert.Equal("Receiving", tracked.LifecycleStage);
    }

    [Fact]
    public async Task FullyIssuedRequisitionIsNotCompletedBeforeReceiving()
    {
        var row = await SeedAsync(status: RequisitionStatus.Fulfilled);
        await IssuanceAsync(row, 10);
        await DeliveryAsync(row, 10, dispatched: true);
        var tracked = (await Query().GetByIdAsync(row.Id, default))!.Requisition;
        Assert.Equal("AwaitingReceiving", tracked.LifecycleStage);
        Assert.Equal(10, tracked.OutstandingQuantity);
    }

    [Fact]
    public async Task OpenOrUnderReviewExceptionBlocksCompletionUntilResolved()
    {
        var row = await SeedAsync(status: RequisitionStatus.Fulfilled);
        var shipping = await DeliveryAsync(row, 10, dispatched: true);
        await ReceiptAsync(row, shipping.Id, 10);
        var exception = await ExceptionAsync(row, shipping.Id);
        var detail = await Query().GetByIdAsync(row.Id, default);
        Assert.Equal("Exception", detail!.Requisition.LifecycleStage);
        Assert.True(detail.Requisition.HasOpenException);
        exception.StartReview(Guid.NewGuid(), _employee);
        await _fulfillment.SaveChangesAsync();
        Assert.True((await Query().GetByIdAsync(row.Id, default))!.Requisition.HasOpenException);
        exception.Resolve(Guid.NewGuid(), _employee, "Resolved", "Checked", null);
        await _fulfillment.SaveChangesAsync();
        detail = await Query().GetByIdAsync(row.Id, default);
        Assert.Equal("Completed", detail!.Requisition.LifecycleStage);
        Assert.Equal(0, detail.Requisition.OutstandingQuantity);
        Assert.False(detail.Requisition.HasOpenException);
        Assert.Contains(detail.Timeline, item => item.EventType == "ExceptionResolved");
    }

    [Theory]
    [InlineData(RequisitionStatus.Draft, "Draft")]
    [InlineData(RequisitionStatus.Submitted, "ApprovalInProgress")]
    [InlineData(RequisitionStatus.Approved, "Approved")]
    [InlineData(RequisitionStatus.Rejected, "Rejected")]
    [InlineData(RequisitionStatus.Cancelled, "Cancelled")]
    public async Task LifecycleRespectsRequisitionState(RequisitionStatus status, string stage)
    {
        var row = await SeedAsync(status: status);
        var result = (await Query().GetByIdAsync(row.Id, default))!.Requisition;
        Assert.Equal(stage, result.LifecycleStage);
        if (status is RequisitionStatus.Draft or RequisitionStatus.Rejected) Assert.Equal(0, result.ApprovedQuantity);
    }

    [Fact]
    public async Task ShowsPendingApprovalStepAndDoesNotInventSubmissionDates()
    {
        var draft = await SeedAsync();
        var submitted = await SeedAsync(status: RequisitionStatus.Submitted);
        await ApprovalAsync(submitted, completed: false);
        var detail = (await Query().GetByIdAsync(submitted.Id, default))!;
        Assert.Equal(1, detail.Requisition.CurrentApprovalStep);
        Assert.NotNull(detail.Requisition.SubmittedAtUtc);
        Assert.Null(detail.Requisition.FinalApprovedAtUtc);
        Assert.Null((await Query().GetByIdAsync(draft.Id, default))!.Requisition.SubmittedAtUtc);
    }

    [Fact]
    public async Task SearchStatusStageAndPaginationApplyBeforePageSelection()
    {
        await SeedAsync();
        var row = await SeedAsync(status: RequisitionStatus.Submitted);
        var result = await Query().GetAsync(new() { Search = row.RequisitionNumber.ToLowerInvariant(), Status = "Submitted", Progress = "ApprovalInProgress", PageSize = 1 }, default);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(row.Id, Assert.Single(result.Items).Id);
        var second = await Query().GetAsync(new() { PageSize = 1, Page = 2 }, default);
        Assert.Equal(2, second.TotalCount);
        Assert.Single(second.Items);
    }

    [Fact]
    public async Task LatestActivitySortingUsesEventsAcrossModulesBeforePagination()
    {
        var old = await SeedAsync();
        await SeedAsync();
        var record = await FulfillmentAsync(old);
        var future = DateTime.UtcNow.AddDays(1);
        var activity = new FulfillmentEvent(record.Id, old.Id, FulfillmentEventType.FulfillmentResumed, _employee);
        _fulfillment.Add(activity);
        _fulfillment.Entry(activity).Property(item => item.OccurredAtUtc).CurrentValue = future;
        await _fulfillment.SaveChangesAsync();
        var result = await Query().GetAsync(new() { PageSize = 1 }, default);
        Assert.Equal(old.Id, Assert.Single(result.Items).Id);
        Assert.Equal(future, result.Items[0].LastActivityAtUtc);
    }

    [Fact]
    public async Task SubmissionSortingLeavesUnknownDatesLast()
    {
        await SeedAsync();
        var submitted = await SeedAsync(status: RequisitionStatus.Submitted);
        await ApprovalAsync(submitted, completed: false);
        foreach (var descending in new[] { true, false })
        {
            var result = await Query().GetAsync(new() { SortBy = "submittedAt", Descending = descending }, default);
            Assert.Equal(submitted.Id, result.Items[0].Id);
        }
    }

    [Fact]
    public async Task TimelineReusesMilestonesInOrderWithoutDuplicateDocumentEventsOrWarehouseRemarks()
    {
        var row = await SeedAsync(status: RequisitionStatus.Fulfilled);
        await ApprovalAsync(row, completed: true);
        var record = await FulfillmentAsync(row);
        var issuance = await IssuanceAsync(row, 10);
        var shipping = await DeliveryAsync(row, 10, dispatched: true);
        await ReceiptAsync(row, shipping.Id, 10);
        var hidden = new FulfillmentEvent(record.Id, row.Id, FulfillmentEventType.ItemPicked, _employee, remarks: "Private warehouse location");
        var verified = new FulfillmentEvent(record.Id, row.Id, FulfillmentEventType.ItemsVerified, _employee);
        var issued = new FulfillmentEvent(record.Id, row.Id, FulfillmentEventType.InventoryIssued, _employee);
        var completed = new FulfillmentEvent(record.Id, row.Id, FulfillmentEventType.FulfillmentCompleted, _employee);
        _fulfillment.AddRange(hidden, verified, issued, completed);
        await _fulfillment.SaveChangesAsync();
        var count = await _fulfillment.FulfillmentEvents.CountAsync();
        var detail = (await Query().GetByIdAsync(row.Id, default))!;
        Assert.Equal(detail.Timeline.OrderBy(item => item.OccurredAtUtc).ThenBy(item => item.Id, StringComparer.Ordinal), detail.Timeline);
        Assert.Contains(detail.Timeline, item => item.EventType == "Created");
        Assert.Contains(detail.Timeline, item => item.EventType == "Submitted");
        Assert.Contains(detail.Timeline, item => item.EventType == "Approved");
        Assert.Contains(detail.Timeline, item => item.EventType == "PreparationCompleted");
        Assert.Single(detail.Timeline, item => item.EventType == "IssuanceRecorded" && item.ReferenceNumber == issuance.IssuanceNumber);
        Assert.Contains(detail.Timeline, item => item.EventType == "Dispatched");
        Assert.Contains(detail.Timeline, item => item.EventType == "Received");
        Assert.Contains(detail.Timeline, item => item.EventType == "Completed");
        Assert.DoesNotContain(detail.Timeline, item => item.EventType == "ItemPicked");
        Assert.Equal(count, await _fulfillment.FulfillmentEvents.CountAsync());
        Assert.DoesNotContain(typeof(RequisitionTrackingItem).GetProperties(), property => property.Name.Contains("Warehouse") || property.Name.Contains("StorageLocation"));
    }

    [Theory]
    [InlineData("Get")]
    [InlineData("GetById")]
    public void TrackingEndpointsAreReadOnlyAndRequireRequisitionRead(string action)
    {
        var method = typeof(global::Requisitions.Presentation.Controllers.RequisitionTrackingController).GetMethod(action)!;
        var authorization = Assert.Single(method.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true));
        Assert.Equal("permission:requisitions.read", ((Microsoft.AspNetCore.Authorization.AuthorizeAttribute)authorization).Policy);
        Assert.Single(method.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.HttpGetAttribute), true));
        Assert.Empty(method.GetCustomAttributes(typeof(Microsoft.AspNetCore.Mvc.HttpPostAttribute), true));
    }

    [Fact]
    public async Task PartialAuditHistoryStillIncludesMissingPersistedStepDecisionsOnce()
    {
        var row = await SeedAsync(status: RequisitionStatus.Approved);
        var secondApprover = Guid.NewGuid();
        var approval = new RequisitionApproval(row.Id, row.DepartmentId, [(_employee, 1), (secondApprover, 2)]);
        approval.ApproveCurrentStep(_employee);
        approval.ApproveCurrentStep(secondApprover);
        _approvals.Add(approval);
        _approvals.Add(new ApprovalAuditLog(_employee, ApprovalAuditAction.StepApproved,
            requisitionApprovalId: approval.Id, requisitionId: row.Id, sequenceOrder: 1));
        await _approvals.SaveChangesAsync();
        var detail = (await Query().GetByIdAsync(row.Id, default))!;
        Assert.Equal(2, detail.Timeline.Count(item => item.EventType == "ApprovalDecisionApproved"));
        Assert.Single(detail.Timeline, item => item.EventType == "Approved");
    }

    [Theory]
    [InlineData(0, 25, "latestActivity", "", "")]
    [InlineData(1, 101, "latestActivity", "", "")]
    [InlineData(int.MaxValue, 100, "latestActivity", "", "")]
    [InlineData(1, 25, "unknown", "", "")]
    [InlineData(1, 25, "latestActivity", "unknown", "")]
    [InlineData(1, 25, "latestActivity", "", "unknown")]
    public async Task InvalidFiltersAreRejected(int page, int pageSize, string sort, string status, string progress)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Query().GetAsync(new() { Page = page, PageSize = pageSize, SortBy = sort, Status = status, Progress = progress }, default));
    }

    private RequisitionTrackingQuery Query() => Query(_department, []);
    private RequisitionTrackingQuery Query(Guid? department, string[] permissions) => Create(new(Guid.NewGuid(), _employee, department, permissions));
    private RequisitionTrackingQuery Create(AccessContext? access) => new(_requisitions, _approvals, _fulfillment, _delivery,
        _organization, _visibility, new FakeProcessingDepartmentDirectory(_processing), new ReceivingRepository(_fulfillment), new FakeAccessContextProvider(access));

    private async Task<Requisition> SeedAsync(Guid? department = null, RequisitionStatus status = RequisitionStatus.Draft)
    {
        var owner = department ?? _department;
        var creator = _organization.AddEmployee(owner, $"EMP-{Guid.NewGuid():N}", "Department", "Colleague");
        var row = new Requisition(creator, owner, Guid.NewGuid(), "Tracking test");
        row.AssignRequisitionNumber($"CS-26-12-{await _requisitions.Requisitions.CountAsync() + 1:D3}");
        row.AddItem(new(row.Id, Guid.NewGuid(), Guid.NewGuid(), 10, 1));
        _requisitions.Add(row);
        _requisitions.Entry(row).Property(item => item.Status).CurrentValue = status;
        await _requisitions.SaveChangesAsync();
        return row;
    }

    private async Task ApprovalAsync(Requisition row, bool completed)
    {
        var approval = new RequisitionApproval(row.Id, row.DepartmentId, [(_employee, 1)]);
        if (completed) approval.ApproveCurrentStep(_employee);
        _approvals.Add(approval);
        await _approvals.SaveChangesAsync();
    }

    private async Task<FulfillmentRecord> FulfillmentAsync(Requisition row)
    {
        var record = new FulfillmentRecord(row.Id, row.RequisitionNumber, row.DepartmentId, row.RequestedByEmployeeId,
            _processing, DateTime.UtcNow, _employee, row.Items.Select(item => (item.Id, item.InventoryItemId, item.QuantityRequested)));
        _fulfillment.Add(record); await _fulfillment.SaveChangesAsync(); return record;
    }

    private async Task<RequisitionIssuance> IssuanceAsync(Requisition row, decimal quantity, bool cancelled = false)
    {
        var issuance = new RequisitionIssuance($"ISS-{Guid.NewGuid():N}"[..25], row.Id, _employee, Guid.NewGuid());
        issuance.AddItem(new(issuance.Id, row.Items.First().Id, row.Items.First().InventoryItemId, Guid.NewGuid(), quantity));
        issuance.MarkIssued(); if (cancelled) issuance.Cancel();
        _requisitions.Add(issuance); await _requisitions.SaveChangesAsync(); return issuance;
    }

    private async Task<global::Delivery.Domain.Entities.Delivery> DeliveryAsync(Requisition row, decimal quantity, bool dispatched)
    {
        var shipping = new global::Delivery.Domain.Entities.Delivery($"DEL-{Guid.NewGuid():N}", row.Id, _employee);
        shipping.AddItem(new(row.Items.First().InventoryItemId, Guid.NewGuid(), quantity));
        if (dispatched) { shipping.MarkReadyForDispatch(_employee); shipping.Dispatch(_employee); }
        _delivery.Add(shipping); await _delivery.SaveChangesAsync(); return shipping;
    }

    private async Task ReceiptAsync(Requisition row, Guid deliveryId, decimal quantity)
    {
        _fulfillment.Add(new DeliveryReceipt
        {
            RequestId = Guid.NewGuid(), DeliveryId = deliveryId, RequisitionId = row.Id, IssuanceId = Guid.NewGuid(),
            RecordedByEmployeeId = _employee, ReceivedByEmployeeId = row.RequestedByEmployeeId, ReceiverDepartmentId = row.DepartmentId,
            ReceiverName = "Receiver", ReceiverDepartment = "Department", PreviousStatus = "AwaitingReceiving", NewStatus = "PartiallyReceived",
            Lines = [new() { DeliveryItemId = Guid.NewGuid(), IssuanceItemId = Guid.NewGuid(), RequisitionItemId = row.Items.First().Id, QuantityReceived = quantity }]
        });
        await _fulfillment.SaveChangesAsync();
    }

    private async Task<DeliveryReceivingException> ExceptionAsync(Requisition row, Guid deliveryId)
    {
        var exception = new DeliveryReceivingException { DeliveryId = deliveryId, DeliveryItemId = Guid.NewGuid(), RequisitionId = row.Id,
            RequestId = Guid.NewGuid(), Type = ReceivingDiscrepancyType.Other, ExpectedQuantity = 10, ReceivedQuantity = 10,
            DiscrepancyQuantity = 1, Description = "Discrepancy", RecordedByEmployeeId = _employee };
        _fulfillment.Add(exception); await _fulfillment.SaveChangesAsync(); return exception;
    }

    private static DbContextOptions<T> Options<T>() where T : DbContext => new DbContextOptionsBuilder<T>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    public async ValueTask DisposeAsync()
    {
        await _requisitions.DisposeAsync(); await _approvals.DisposeAsync(); await _fulfillment.DisposeAsync(); await _delivery.DisposeAsync();
    }
}
