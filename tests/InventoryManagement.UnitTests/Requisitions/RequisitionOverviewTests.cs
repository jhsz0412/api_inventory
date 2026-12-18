using Approvals.Domain.Entities;
using Approvals.Infrastructure.Persistence;
using BuildingBlocks.Application.Security;
using Delivery.Infrastructure.Persistence;
using Delivery.Infrastructure.Persistence.Repositories;
using Fulfillment.Domain.Entities;
using Fulfillment.Domain.Enums;
using Fulfillment.Infrastructure.Persistence;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Contracts;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.UnitTests.Requisitions;

public sealed class RequisitionOverviewTests : IAsyncDisposable
{
    private readonly RequisitionsDbContext _requisitions = new(Options<RequisitionsDbContext>());
    private readonly ApprovalsDbContext _approvals = new(Options<ApprovalsDbContext>());
    private readonly FulfillmentDbContext _fulfillment = new(Options<FulfillmentDbContext>());
    private readonly DeliveryDbContext _delivery = new(Options<DeliveryDbContext>());
    private readonly Guid _department = Guid.NewGuid();
    private readonly Guid _processing = Guid.NewGuid();
    private readonly Guid _employee = Guid.NewGuid();

    [Fact]
    public async Task Department_IncludesOtherCreatorsButExcludesOtherDepartments()
    {
        var own = await AddAsync(_department);
        await AddAsync(Guid.NewGuid());
        var result = await Query(_department).GetAsync(default);
        Assert.Equal("Department", result.AccessScope);
        Assert.Equal(1, result.Total);
        Assert.Equal(1, result.Counts["Draft"]);
        Assert.Equal(own.Id, Assert.Single(result.RecentRequisitions).Id);
        Assert.NotEqual(_employee, own.RequestedByEmployeeId);
    }

    [Fact]
    public async Task Global_IncludesAllDepartmentsEvenWithoutDepartmentMembership()
    {
        await AddAsync(_department);
        await AddAsync(Guid.NewGuid(), RequisitionStatus.Rejected);
        var result = await Query(null, "data.global.read").GetAsync(default);
        Assert.Equal("Global", result.AccessScope);
        Assert.Equal(2, result.Total);
        Assert.Equal(1, result.Counts["Rejected"]);
    }

    [Fact]
    public async Task MissingDepartment_DeniesInsteadOfReturningGlobalCounts()
    {
        await AddAsync(_department);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Query(null).GetAsync(default));
    }

    [Fact]
    public async Task MissingContext_Denies()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CreateQuery(null).GetAsync(default));
    }

    [Fact]
    public async Task Processing_ExcludesPrivateDraftsAndUnapprovedRecords()
    {
        await AddAsync(_department);
        await AddAsync(_department, RequisitionStatus.Submitted);
        await AddAsync(_department, RequisitionStatus.Approved); // no completed workflow
        var approved = await AddAsync(_department, RequisitionStatus.Approved);
        await AddApprovalAsync(approved, completed: true);
        var result = await Query(_processing, "fulfillment.read").GetAsync(default);
        Assert.Equal("ProcessingDepartment", result.AccessScope);
        Assert.Equal(approved.Id, Assert.Single(result.RecentRequisitions).Id);
        Assert.Equal(1, result.Counts["Approved"]);
        Assert.Equal(0, result.Counts["Draft"]);
        Assert.Equal(0, result.Counts["Submitted"]);
    }

    [Fact]
    public async Task ProcessingDepartment_WithoutProcessingPermissionGetsOnlyOwnDepartment()
    {
        await AddAsync(_department, RequisitionStatus.Approved);
        await AddAsync(_processing);
        var result = await Query(_processing).GetAsync(default);
        Assert.Equal("Department", result.AccessScope);
        Assert.Equal(1, result.Total);
        Assert.Equal(_processing, Assert.Single(result.RecentRequisitions).DepartmentId);
    }

    [Fact]
    public async Task AssignedApprover_DoesNotGainDepartmentStatistics()
    {
        var other = await AddAsync(Guid.NewGuid(), RequisitionStatus.Submitted);
        await AddApprovalAsync(other, completed: false);
        var result = await Query(_department).GetAsync(default);
        Assert.Equal(0, result.Total);
        Assert.Empty(result.RecentRequisitions);
    }

    [Fact]
    public async Task Counts_DistinguishActiveApprovalAndDeduplicateDeliveryProgress()
    {
        var pending = await AddAsync(_department, RequisitionStatus.Submitted);
        await AddApprovalAsync(pending, completed: false);
        await AddAsync(_department, RequisitionStatus.Submitted);
        var partial = await AddAsync(_department, RequisitionStatus.Fulfilled);
        var completed = await AddAsync(_department, RequisitionStatus.Fulfilled);
        await AddAsync(_department, RequisitionStatus.Cancelled);
        await AddProgressAsync(partial, FulfillmentStatus.PartiallyReceived);
        await AddProgressAsync(completed, FulfillmentStatus.Completed);
        for (var i = 0; i < 2; i++)
        {
            var delivery = new global::Delivery.Domain.Entities.Delivery($"DEL-{i}", partial.Id, _employee);
            _delivery.Add(delivery);
            _delivery.Entry(delivery).Property(row => row.DispatchedAtUtc).CurrentValue = DateTime.UtcNow;
        }
        await _delivery.SaveChangesAsync();
        AddException(partial.Id, ReceivingExceptionStatus.Open);
        AddException(partial.Id, ReceivingExceptionStatus.UnderReview);
        AddException(partial.Id, ReceivingExceptionStatus.Resolved);
        AddException(Guid.NewGuid(), ReceivingExceptionStatus.Open);
        await _fulfillment.SaveChangesAsync();
        var result = await Query(_department).GetAsync(default);
        Assert.Equal(5, result.Total);
        Assert.Equal(2, result.Counts["Submitted"]);
        Assert.Equal(1, result.Counts["ApprovalInProgress"]);
        Assert.Equal(1, result.Counts["Cancelled"]);
        Assert.Equal(1, result.Counts["FulfillmentInProgress"]);
        Assert.Equal(1, result.Counts["Dispatched"]);
        Assert.Equal(1, result.Counts["PartiallyReceived"]);
        Assert.Equal(1, result.Counts["Completed"]);
        Assert.Equal(2, result.Counts["OpenExceptions"]);
    }

    [Fact]
    public async Task Processing_IncludesItsCompletedRecordsButNotAnotherProcessingDepartmentsRecords()
    {
        var completed = await AddAsync(_department, RequisitionStatus.Fulfilled);
        await AddProgressAsync(completed, FulfillmentStatus.Completed);
        var unrelated = await AddAsync(Guid.NewGuid(), RequisitionStatus.Fulfilled);
        await AddProgressAsync(unrelated, FulfillmentStatus.Completed);
        var unrelatedRecord = await _fulfillment.FulfillmentRecords.SingleAsync(row => row.RequisitionId == unrelated.Id);
        _fulfillment.Entry(unrelatedRecord).Property(row => row.ProcessingDepartmentId).CurrentValue = Guid.NewGuid();
        await _fulfillment.SaveChangesAsync();
        var result = await Query(_processing, "fulfillment.read").GetAsync(default);
        Assert.Equal(1, result.Total);
        Assert.Equal(1, result.Counts["Completed"]);
        Assert.Equal(completed.Id, Assert.Single(result.RecentRequisitions).Id);
    }

    [Fact]
    public async Task Recent_IsLimitedToTenWithoutLimitingTotals()
    {
        for (var i = 0; i < 12; i++) await AddAsync(_department);
        var result = await Query(_department).GetAsync(default);
        Assert.Equal(12, result.Total);
        Assert.Equal(10, result.RecentRequisitions.Count);
        Assert.Equal(result.RecentRequisitions.OrderByDescending(row => row.RequestedAtUtc).Select(row => row.Id),
            result.RecentRequisitions.Select(row => row.Id));
    }

    private RequisitionOverviewQuery Query(Guid? department, params string[] permissions) =>
        CreateQuery(new AccessContext(Guid.NewGuid(), _employee, department, permissions));

    private RequisitionOverviewQuery CreateQuery(AccessContext? access) => new(
        _requisitions, _approvals, _fulfillment,
        new DeliveryRepository(_delivery), new ProcessingDepartment(_processing), new FakeAccessContextProvider(access));

    private async Task<Requisition> AddAsync(Guid department, RequisitionStatus status = RequisitionStatus.Draft)
    {
        var row = new Requisition(Guid.NewGuid(), department, Guid.NewGuid(), "Overview test");
        row.AssignRequisitionNumber($"CS-26-12-{await _requisitions.Requisitions.CountAsync() + 1:D3}");
        row.AddItem(new RequisitionItem(row.Id, Guid.NewGuid(), Guid.NewGuid(), 10, 1));
        _requisitions.Add(row);
        _requisitions.Entry(row).Property(item => item.Status).CurrentValue = status;
        await _requisitions.SaveChangesAsync();
        return row;
    }

    private async Task AddApprovalAsync(Requisition requisition, bool completed)
    {
        var approval = new RequisitionApproval(requisition.Id, requisition.DepartmentId, [(_employee, 1)]);
        if (completed) approval.ApproveCurrentStep(_employee);
        _approvals.Add(approval);
        await _approvals.SaveChangesAsync();
    }

    private async Task AddProgressAsync(Requisition requisition, FulfillmentStatus status)
    {
        var record = new FulfillmentRecord(requisition.Id, requisition.RequisitionNumber, requisition.DepartmentId,
            requisition.RequestedByEmployeeId, _processing, DateTime.UtcNow, _employee,
            requisition.Items.Select(item => (item.Id, item.InventoryItemId, item.QuantityRequested)));
        _fulfillment.Add(record);
        _fulfillment.Entry(record).Property(row => row.Status).CurrentValue = status;
        await _fulfillment.SaveChangesAsync();
    }

    private void AddException(Guid requisitionId, ReceivingExceptionStatus status)
    {
        var exception = new DeliveryReceivingException
        {
            DeliveryId = Guid.NewGuid(), DeliveryItemId = Guid.NewGuid(), RequisitionId = requisitionId,
            RequestId = Guid.NewGuid(), Type = ReceivingDiscrepancyType.Other, ExpectedQuantity = 10,
            ReceivedQuantity = 0, DiscrepancyQuantity = 1, Description = "Test", RecordedByEmployeeId = _employee
        };
        _fulfillment.Add(exception);
        _fulfillment.Entry(exception).Property(row => row.Status).CurrentValue = status;
    }

    private static DbContextOptions<T> Options<T>() where T : DbContext =>
        new DbContextOptionsBuilder<T>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    private sealed class ProcessingDepartment(Guid id) : IProcessingDepartmentDirectory
    {
        public Task<Guid?> GetProcessingDepartmentIdAsync(CancellationToken cancellationToken = default) => Task.FromResult<Guid?>(id);
    }

    public async ValueTask DisposeAsync()
    {
        await _requisitions.DisposeAsync();
        await _approvals.DisposeAsync();
        await _fulfillment.DisposeAsync();
        await _delivery.DisposeAsync();
    }
}
