using Approvals.Domain.Entities;
using Approvals.Infrastructure.Persistence;
using BuildingBlocks.Application.Security;
using Fulfillment.Domain.Entities;
using Fulfillment.Infrastructure.Persistence;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Planning.Domain.Entities;
using Planning.Infrastructure.Persistence;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Requisitions.Domain.Entities;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.UnitTests.Requisitions;

public sealed class RequisitionListTests : IAsyncDisposable
{
    private readonly RequisitionsDbContext _requisitions = new(Options<RequisitionsDbContext>());
    private readonly OrganizationDbContext _organization = new(Options<OrganizationDbContext>());
    private readonly PlanningDbContext _planning = new(Options<PlanningDbContext>());
    private readonly ApprovalsDbContext _approvals = new(Options<ApprovalsDbContext>());
    private readonly FulfillmentDbContext _fulfillment = new(Options<FulfillmentDbContext>());
    private readonly Guid _department = Guid.NewGuid();
    private readonly Guid _otherDepartment = Guid.NewGuid();
    private readonly Guid _caller = Guid.NewGuid();

    [Fact]
    public async Task DepartmentMembershipIncludesAllCreatorsAndExcludesOtherDepartmentsAndOptions()
    {
        var first = await AddAsync(_department, "Alice");
        var second = await AddAsync(_department, "Bob");
        var other = await AddAsync(_otherDepartment, "Private");
        var result = await Query().GetAsync(new(), default);
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(2, result.Items.Count);
        Assert.Contains(result.Items, row => row.Id == first.Id && row.CreatorName == "Alice Requester");
        Assert.Contains(result.Items, row => row.Id == second.Id && row.CreatorName == "Bob Requester");
        Assert.DoesNotContain(result.Items, row => row.Id == other.Id);
        Assert.DoesNotContain(result.Creators, option => option.Id == other.RequestedByEmployeeId);
        Assert.DoesNotContain(result.FiscalYears, option => option.Id == other.FiscalYearId);
        Assert.All(result.Items, row => Assert.NotEqual(_caller, row.RequestedByEmployeeId));
    }

    [Fact]
    public async Task GlobalReadCanSeeAllDepartmentsWithoutDepartmentMembership()
    {
        await AddAsync(_department, "Alice");
        await AddAsync(_otherDepartment, "Private");
        var result = await CreateQuery(new(Guid.NewGuid(), _caller, null, ["data.global.read"]))
            .GetAsync(new(), default);
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(2, result.Creators.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingDepartmentOrContextReturnsNoData(bool missingContext)
    {
        await AddAsync(_department, "Alice");
        var result = await CreateQuery(missingContext ? null : new(Guid.NewGuid(), _caller, null, []))
            .GetAsync(new(), default);
        Assert.Equal(0, result.TotalCount);
        Assert.Empty(result.Items);
        Assert.Empty(result.Creators);
        Assert.Empty(result.FiscalYears);
    }

    [Fact]
    public async Task ProcessingPermissionsDoNotWidenDepartmentList()
    {
        await AddAsync(_department, "Processing");
        await AddAsync(_otherDepartment, "Private");
        var result = await CreateQuery(new(Guid.NewGuid(), _caller, _department,
            ["fulfillment.read", "requisitions.issue", "deliveries.dispatch"]))
            .GetAsync(new(), default);
        Assert.Equal(_department, Assert.Single(result.Items).DepartmentId);
        Assert.Single(result.Creators);
    }

    [Fact]
    public async Task AssignedApproverDoesNotGainAccessToDepartmentList()
    {
        var other = await AddAsync(_otherDepartment, "Private");
        _approvals.Add(new RequisitionApproval(other.Id, _otherDepartment, [(_caller, 1)]));
        await _approvals.SaveChangesAsync();
        var result = await Query().GetAsync(new(), default);
        Assert.Empty(result.Items);
        Assert.Empty(result.Creators);
    }

    [Theory]
    [InlineData("number")]
    [InlineData("purpose")]
    [InlineData("creator")]
    [InlineData("recipient")]
    [InlineData("employeeNumber")]
    public async Task SearchMatchesAuthorizedNumbersPurposeAndPeople(string field)
    {
        var wanted = await AddAsync(_department, "Alice", "Laboratory consumables");
        await AddAsync(_department, "Bob", "Office equipment");
        await AddAsync(_otherDepartment, "Private", "Laboratory consumables");
        var recipient = new Employee("REC-123", "Charlie", "Receiver", _department);
        _organization.Add(recipient);
        await _organization.SaveChangesAsync();
        _requisitions.Entry(wanted).Property(row => row.ReceivedByEmployeeId).CurrentValue = recipient.Id;
        await _requisitions.SaveChangesAsync();
        var term = field switch
        {
            "number" => wanted.RequisitionNumber,
            "purpose" => "LABORATORY",
            "creator" => "alice requester",
            "recipient" => "charlie receiver",
            _ => "REC-123"
        };
        var result = await Query().GetAsync(new() { Search = $" {term} " }, default);
        Assert.Equal(wanted.Id, Assert.Single(result.Items).Id);
        Assert.Equal("Charlie Receiver", result.Items[0].RecipientName);
    }

    [Fact]
    public async Task FiltersCombineBeforePaginationAndUseInclusiveUtcDates()
    {
        var wanted = await AddAsync(_department, "Alice");
        var excluded = await AddAsync(_department, "Bob");
        SetDate(wanted, new DateTime(2026, 12, 15, 23, 59, 59, DateTimeKind.Utc));
        SetDate(excluded, new DateTime(2026, 12, 16, 0, 0, 0, DateTimeKind.Utc));
        _requisitions.Entry(wanted).Property(row => row.Status).CurrentValue = RequisitionStatus.Approved;
        await _requisitions.SaveChangesAsync();
        var approval = new RequisitionApproval(wanted.Id, _department, [(_caller, 1)]);
        approval.ApproveCurrentStep(_caller);
        _approvals.Add(approval);
        await _approvals.SaveChangesAsync();
        var result = await Query().GetAsync(new()
        {
            Search = "Alice", Status = "Approved", ApprovalStatus = "Approved", CreatorId = wanted.RequestedByEmployeeId,
            FiscalYearId = wanted.FiscalYearId, FromDate = new(2026, 12, 15), ToDate = new(2026, 12, 15), PageSize = 1
        }, default);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(wanted.Id, Assert.Single(result.Items).Id);
        Assert.Equal("Approved", result.Items[0].ApprovalStatus);
        // Choices remain available even when a filter narrows the records.
        Assert.Equal(2, result.Creators.Count);
    }

    [Theory]
    [InlineData("NotStarted")]
    [InlineData("InProgress")]
    [InlineData("Approved")]
    [InlineData("Rejected")]
    public async Task ApprovalFilterUsesWorkflowState(string approvalStatus)
    {
        foreach (var state in new[] { "NotStarted", "InProgress", "Approved", "Rejected" })
        {
            var row = await AddAsync(_department, state);
            if (state == "NotStarted") continue;
            var approval = new RequisitionApproval(row.Id, _department, [(_caller, 1)]);
            if (state == "Approved") approval.ApproveCurrentStep(_caller);
            if (state == "Rejected") approval.RejectCurrentStep(_caller);
            _approvals.Add(approval);
        }
        await _approvals.SaveChangesAsync();
        var result = await Query().GetAsync(new() { ApprovalStatus = approvalStatus }, default);
        Assert.Equal(approvalStatus, Assert.Single(result.Items).ApprovalStatus);
        Assert.Equal(1, result.TotalCount);
    }

    [Fact]
    public async Task ExistingNoQueryEndpointRetainsItsArrayResponse()
    {
        await using var app = await RequisitionTestApp.CreateAsync();
        var draft = await app.CreateDraftAsync();
        var controller = new global::Requisitions.Presentation.Controllers.RequisitionsController(app.Service, null!)
        {
            ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext
            {
                HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext()
            }
        };
        var action = await controller.GetAll(new(), Query(), default);
        var result = Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(action.Result);
        var rows = Assert.IsAssignableFrom<IReadOnlyCollection<RequisitionResponse>>(result.Value);
        Assert.Equal(draft.Id, Assert.Single(rows).Id);
    }

    [Fact]
    public async Task PagedEndpointReturnsTheFilteredEnvelope()
    {
        var row = await AddAsync(_department, "Alice");
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        context.Request.QueryString = new("?paged=true");
        var controller = new global::Requisitions.Presentation.Controllers.RequisitionsController(null!, null!)
        {
            ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext { HttpContext = context }
        };
        var action = await controller.GetAll(new() { Paged = true, Search = "Alice" }, Query(), default);
        var result = Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(action.Result);
        var page = Assert.IsType<RequisitionListResponse>(result.Value);
        Assert.Equal(row.Id, Assert.Single(page.Items).Id);
    }

    [Theory]
    [InlineData("status")]
    [InlineData("creator")]
    [InlineData("fiscalYear")]
    [InlineData("date")]
    public async Task EachFilterIndependentlyNarrowsResults(string filter)
    {
        var wanted = await AddAsync(_department, "Alice");
        var other = await AddAsync(_department, "Bob");
        _requisitions.Entry(wanted).Property(row => row.Status).CurrentValue = RequisitionStatus.Approved;
        SetDate(wanted, new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc));
        SetDate(other, new(2026, 12, 16, 0, 0, 0, DateTimeKind.Utc));
        await _requisitions.SaveChangesAsync();
        var request = filter switch
        {
            "status" => new RequisitionListRequest { Status = "Approved" },
            "creator" => new RequisitionListRequest { CreatorId = wanted.RequestedByEmployeeId },
            "fiscalYear" => new RequisitionListRequest { FiscalYearId = wanted.FiscalYearId },
            _ => new RequisitionListRequest { FromDate = new(2026, 12, 15), ToDate = new(2026, 12, 15) }
        };
        var result = await Query().GetAsync(request, default);
        Assert.Equal(wanted.Id, Assert.Single(result.Items).Id);
        Assert.Equal(1, result.TotalCount);
    }

    [Fact]
    public async Task ForeignCreatorAndYearFiltersCannotWidenScope()
    {
        await AddAsync(_department, "Alice");
        var other = await AddAsync(_otherDepartment, "Private");
        var result = await Query().GetAsync(new() { CreatorId = other.RequestedByEmployeeId, FiscalYearId = other.FiscalYearId }, default);
        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalCount);
    }

    [Fact]
    public async Task SortingAndPaginationAreStableAndRetainTotalCount()
    {
        for (var index = 0; index < 5; index++) await AddAsync(_department, $"Creator{index}", $"Purpose {index}");
        var first = await Query().GetAsync(new() { SortBy = "purpose", Descending = false, PageSize = 2 }, default);
        var second = await Query().GetAsync(new() { SortBy = "purpose", Descending = false, PageSize = 2, Page = 2 }, default);
        Assert.Equal(5, first.TotalCount);
        Assert.Equal(5, second.TotalCount);
        Assert.Equal(["Purpose 0", "Purpose 1"], first.Items.Select(row => row.Purpose));
        Assert.Equal(["Purpose 2", "Purpose 3"], second.Items.Select(row => row.Purpose));
        var reversed = await Query().GetAsync(new() { SortBy = "purpose", Descending = true, PageSize = 2 }, default);
        Assert.Equal("Purpose 4", reversed.Items[0].Purpose);
        var beyond = await Query().GetAsync(new() { Page = 100 }, default);
        Assert.Equal(5, beyond.TotalCount);
        Assert.Empty(beyond.Items);
    }

    [Fact]
    public async Task ProgressContainsOnlyAggregateQuantitiesWithoutWarehouseDetails()
    {
        var row = await AddAsync(_department, "Alice");
        row.Items.First().RecordIssuedQuantity(4);
        await _requisitions.SaveChangesAsync();
        var record = new FulfillmentRecord(row.Id, row.RequisitionNumber, _department, row.RequestedByEmployeeId,
            _otherDepartment, DateTime.UtcNow, _caller,
            row.Items.Select(item => (item.Id, item.InventoryItemId, item.QuantityRequested)));
        _fulfillment.Add(record);
        _fulfillment.Entry(record.Items.First()).Property(item => item.ReceivedQuantity).CurrentValue = 2;
        await _fulfillment.SaveChangesAsync();
        var result = Assert.Single((await Query().GetAsync(new(), default)).Items);
        Assert.Equal(10, result.RequestedQuantity);
        Assert.Equal(4, result.IssuedQuantity);
        Assert.Equal(2, result.ReceivedQuantity);
        Assert.Equal("Accepted", result.FulfillmentStatus);
        Assert.DoesNotContain(typeof(RequisitionListItemResponse).GetProperties(),
            property => property.Name.Contains("Warehouse") || property.Name.Contains("StorageLocation"));
    }

    [Theory]
    [InlineData(0, 25, "requestedAt", "", "")]
    [InlineData(1, 101, "requestedAt", "", "")]
    [InlineData(int.MaxValue, 100, "requestedAt", "", "")]
    [InlineData(1, 25, "unknown", "", "")]
    [InlineData(1, 25, "requestedAt", "unknown", "")]
    [InlineData(1, 25, "requestedAt", "1", "")]
    [InlineData(1, 25, "requestedAt", "", "unknown")]
    public async Task RejectsInvalidFilters(int page, int pageSize, string sortBy, string status, string approvalStatus)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Query().GetAsync(new()
        {
            Page = page, PageSize = pageSize, SortBy = sortBy, Status = status, ApprovalStatus = approvalStatus
        }, default));
    }

    [Fact]
    public async Task ExistingDraftEditingSubmissionAndCancellationStillWorkForDepartmentColleague()
    {
        // Exercise application rules with a test-only allocation boundary.
        // SQL Server application locks are outside this in-memory unit test.
        var options = new DbContextOptionsBuilder<RequisitionsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new RequisitionsDbContext(options);
        var ppmp = new FakeRequisitionPpmpService();
        var row = new Requisition(Guid.NewGuid(), _department, Guid.NewGuid(), "Department draft");
        row.AssignRequisitionNumber("CS-26-12-001");
        var item = new RequisitionItem(row.Id, Guid.NewGuid(), Guid.NewGuid(), 2, 1);
        row.AddItem(item);
        db.Add(row);
        await db.SaveChangesAsync();
        ppmp.PpmpItems[item.PPMPItemId] = new(item.PPMPItemId, Guid.NewGuid(), row.FiscalYearId,
            _department, "Approved", true, item.InventoryItemId, 1, 100, 0, 0, 100, 0, 0);
        var service = new global::Requisitions.Application.Services.RequisitionService(
            new InMemoryAuthoringRepository(db),
            new FakeRequisitionInventoryService(), ppmp, new FakeRequisitionOrganizationDirectory(),
            new FakeRequisitionApprovalSummaryProvider(), new FakeAccessContextProvider(new(Guid.NewGuid(), _caller, _department, [])));
        var edited = await service.UpdateItemAsync(row.Id, item.Id, new(3, "Updated by a colleague"));
        Assert.Equal(3, Assert.Single(edited!.Items).QuantityRequested);
        var submitted = await service.SubmitAsync(row.Id);
        Assert.Equal("Submitted", submitted!.Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateItemAsync(row.Id, item.Id, new(4, null)));
        var cancelled = await service.CancelAsync(row.Id);
        Assert.Equal("Cancelled", cancelled!.Status);
    }

    [Fact]
    public async Task RejectsReversedDateRange()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Query().GetAsync(new()
        {
            FromDate = new(2026, 12, 18), ToDate = new(2026, 12, 1)
        }, default));
    }

    private RequisitionListQuery Query() => CreateQuery(new(Guid.NewGuid(), _caller, _department, []));
    private RequisitionListQuery CreateQuery(AccessContext? access) => new(
        _requisitions, _organization, _planning, _approvals, _fulfillment, new FakeAccessContextProvider(access));

    private async Task<Requisition> AddAsync(Guid departmentId, string creatorName, string purpose = "Supplies")
    {
        var count = await _requisitions.Requisitions.CountAsync();
        var creator = new Employee($"EMP-{count}", creatorName, "Requester", departmentId);
        _organization.Add(creator);
        await _organization.SaveChangesAsync();
        var year = new FiscalYear($"FY-{count}", "Fiscal year", new(2026, 1, 1), new(2026, 12, 31));
        _planning.Add(year);
        await _planning.SaveChangesAsync();
        var row = new Requisition(creator.Id, departmentId, year.Id, purpose);
        row.AssignRequisitionNumber($"CS-26-12-{count + 1:D3}");
        row.AddItem(new RequisitionItem(row.Id, Guid.NewGuid(), Guid.NewGuid(), 10, 1));
        _requisitions.Add(row);
        await _requisitions.SaveChangesAsync();
        return row;
    }

    private void SetDate(Requisition row, DateTime date) => _requisitions.Entry(row).Property(item => item.RequestedAtUtc).CurrentValue = date;
    private static DbContextOptions<T> Options<T>() where T : DbContext =>
        new DbContextOptionsBuilder<T>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    private sealed class InMemoryAuthoringRepository(RequisitionsDbContext db) : IRequisitionRepository
    {
        private readonly global::Requisitions.Infrastructure.Persistence.Repositories.RequisitionRepository _inner = new(db);
        public Task<Requisition?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => _inner.GetByIdAsync(id, cancellationToken);
        public Task<Requisition?> GetByIdInDepartmentAsync(Guid id, Guid departmentId, CancellationToken cancellationToken = default) => _inner.GetByIdInDepartmentAsync(id, departmentId, cancellationToken);
        public Task<Requisition?> GetByIdInDepartmentForUpdateAsync(Guid id, Guid departmentId, CancellationToken cancellationToken = default) => _inner.GetByIdInDepartmentForUpdateAsync(id, departmentId, cancellationToken);
        public Task<T> ExecuteWithPpmpAllocationLocksAsync<T>(IReadOnlyCollection<Guid> ids, Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default) => operation(cancellationToken);
        public Task SaveChangesAsync(CancellationToken cancellationToken = default) => _inner.SaveChangesAsync(cancellationToken);
        public Task AddAsync(Requisition requisition, CancellationToken cancellationToken = default) => _inner.AddAsync(requisition, cancellationToken);
        public Task AddItemAsync(RequisitionItem item, CancellationToken cancellationToken = default) => _inner.AddItemAsync(item, cancellationToken);
        public Task<IReadOnlyCollection<Requisition>> GetAllAsync(CancellationToken cancellationToken = default) => _inner.GetAllAsync(cancellationToken);
        public Task<IReadOnlyCollection<Requisition>> GetAllInDepartmentAsync(Guid departmentId, CancellationToken cancellationToken = default) => _inner.GetAllInDepartmentAsync(departmentId, cancellationToken);
        public Task<bool> IsInventoryItemOnOpenRequisitionAsync(Guid inventoryItemId, CancellationToken cancellationToken = default) => _inner.IsInventoryItemOnOpenRequisitionAsync(inventoryItemId, cancellationToken);
        public Task<bool> IsInventoryItemReferencedAsync(Guid inventoryItemId, CancellationToken cancellationToken = default) => _inner.IsInventoryItemReferencedAsync(inventoryItemId, cancellationToken);
        public Task<int> GetNextMonthlySequenceAsync(int year, int month, CancellationToken cancellationToken = default) => _inner.GetNextMonthlySequenceAsync(year, month, cancellationToken);
        public Task<IReadOnlyCollection<RequisitionPpmpUsage>> GetPpmpItemUsageAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default) => _inner.GetPpmpItemUsageAsync(ids, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _requisitions.DisposeAsync();
        await _organization.DisposeAsync();
        await _planning.DisposeAsync();
        await _approvals.DisposeAsync();
        await _fulfillment.DisposeAsync();
    }
}
