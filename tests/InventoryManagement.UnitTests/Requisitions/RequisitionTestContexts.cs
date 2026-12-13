using BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;
using Requisitions.Application.Services;
using Requisitions.Infrastructure.Persistence;
using Requisitions.Infrastructure.Persistence.Repositories;

namespace InventoryManagement.UnitTests.Requisitions;

internal sealed class RequisitionTestApp : IAsyncDisposable
{
    private RequisitionTestApp(
        RequisitionsDbContext db,
        RequisitionService service,
        FakeRequisitionOrganizationDirectory organization,
        FakeRequisitionPpmpService ppmp,
        FakeRequisitionInventoryService inventory,
        FakeRequisitionApprovalSummaryProvider approvals,
        Guid departmentId,
        Guid fiscalYearId,
        Guid requesterId,
        Guid receivingEmployeeId)
    {
        Db = db;
        Service = service;
        Organization = organization;
        Ppmp = ppmp;
        Inventory = inventory;
        Approvals = approvals;
        DepartmentId = departmentId;
        FiscalYearId = fiscalYearId;
        RequesterId = requesterId;
        ReceivingEmployeeId = receivingEmployeeId;
    }

    public RequisitionsDbContext Db { get; }

    public RequisitionService Service { get; }

    public RequisitionRepository Repository { get; private set; } = null!;

    public FakeRequisitionOrganizationDirectory Organization { get; }

    public FakeRequisitionPpmpService Ppmp { get; }

    public FakeRequisitionInventoryService Inventory { get; }

    public FakeRequisitionApprovalSummaryProvider Approvals { get; }

    public Guid DepartmentId { get; }

    public Guid FiscalYearId { get; }

    public Guid RequesterId { get; }

    public Guid ReceivingEmployeeId { get; }

    public static async Task<RequisitionTestApp> CreateAsync()
    {
        var options = new DbContextOptionsBuilder<RequisitionsDbContext>()
            .UseInMemoryDatabase($"requisitions-{Guid.NewGuid():N}")
            .Options;

        var db = new RequisitionsDbContext(options);

        var organization = new FakeRequisitionOrganizationDirectory();
        var departmentId = organization.AddDepartment("RC-001", "Administration");
        var requesterId = organization.AddEmployee(
            departmentId, "EMP-001", "Maria", "Santos");
        var receivingEmployeeId = organization.AddEmployee(
            departmentId, "EMP-002", "Juan", "Dela Cruz");

        var fiscalYearId = Guid.NewGuid();
        var ppmp = new FakeRequisitionPpmpService();
        ppmp.FiscalYears[fiscalYearId] = new RequisitionFiscalYearInfo(
            fiscalYearId, "2026", "Fiscal Year 2026", "Open");

        var inventory = new FakeRequisitionInventoryService();
        var approvals = new FakeRequisitionApprovalSummaryProvider();

        var repository = new RequisitionRepository(db);

        var service = new RequisitionService(
            repository,
            inventory,
            ppmp,
            organization,
            approvals,
            new FakeAccessContextProvider(
                new AccessContext(
                    Guid.NewGuid(),
                    requesterId,
                    departmentId,
                    [])));

        var app = new RequisitionTestApp(
            db,
            service,
            organization,
            ppmp,
            inventory,
            approvals,
            departmentId,
            fiscalYearId,
            requesterId,
            receivingEmployeeId)
        {
            Repository = repository
        };

        await Task.CompletedTask;

        return app;
    }

    public Task<RequisitionResponse> CreateDraftAsync(
        Guid? receivedByEmployeeId = null,
        string purpose = "Office supplies")
    {
        return Service.CreateAsync(
            new CreateRequisitionRequest(
                DepartmentId,
                FiscalYearId,
                purpose,
                receivedByEmployeeId),
            RequesterId);
    }

    public RequisitionService CreateService(AccessContext? accessContext)
    {
        return new RequisitionService(
            Repository,
            Inventory,
            Ppmp,
            Organization,
            Approvals,
            new FakeAccessContextProvider(accessContext));
    }

    public ValueTask DisposeAsync()
    {
        return Db.DisposeAsync();
    }
}

internal sealed class FakeRequisitionOrganizationDirectory
    : IRequisitionOrganizationDirectory
{
    public Dictionary<Guid, RequisitionEmployeeInfo> Employees { get; } = [];

    public Dictionary<Guid, RequisitionDepartmentInfo> Departments { get; } = [];

    public Guid AddDepartment(
        string code = "RC-001",
        string name = "Administration",
        bool isActive = true)
    {
        var id = Guid.NewGuid();

        Departments[id] = new RequisitionDepartmentInfo(
            id, code, name, isActive);

        return id;
    }

    public Guid AddEmployee(
        Guid departmentId,
        string employeeNumber,
        string firstName,
        string lastName,
        string? middleName = null,
        bool isActive = true)
    {
        var id = Guid.NewGuid();

        Employees[id] = new RequisitionEmployeeInfo(
            id,
            employeeNumber,
            firstName,
            middleName,
            lastName,
            departmentId,
            isActive);

        return id;
    }

    public Task<IReadOnlyDictionary<Guid, RequisitionEmployeeInfo>>
        GetEmployeesAsync(
            IReadOnlyCollection<Guid> employeeIds,
            CancellationToken cancellationToken = default)
    {
        var ids = employeeIds.ToHashSet();

        return Task.FromResult<
            IReadOnlyDictionary<Guid, RequisitionEmployeeInfo>>(
            Employees
                .Where(pair => ids.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value));
    }

    public Task<IReadOnlyDictionary<Guid, RequisitionDepartmentInfo>>
        GetDepartmentsAsync(
            IReadOnlyCollection<Guid> departmentIds,
            CancellationToken cancellationToken = default)
    {
        var ids = departmentIds.ToHashSet();

        return Task.FromResult<
            IReadOnlyDictionary<Guid, RequisitionDepartmentInfo>>(
            Departments
                .Where(pair => ids.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value));
    }
}

internal sealed class FakeRequisitionApprovalSummaryProvider
    : IRequisitionApprovalSummaryProvider
{
    public Dictionary<Guid, RequisitionApprovalSummary> Summaries { get; } = [];
    public HashSet<(Guid RequisitionId, Guid EmployeeId)> AssignedApprovers { get; } = [];

    public Task<IReadOnlyDictionary<Guid, RequisitionApprovalSummary>>
        GetSummariesAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default)
    {
        var ids = requisitionIds.ToHashSet();

        return Task.FromResult<
            IReadOnlyDictionary<Guid, RequisitionApprovalSummary>>(
            Summaries
                .Where(pair => ids.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value));
    }

    public Task<bool> IsAssignedApproverAsync(
        Guid requisitionId,
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(
            AssignedApprovers.Contains((requisitionId, employeeId)));
    }
}

internal sealed class FakeRequisitionPpmpService
    : IRequisitionPpmpService
{
    public bool FiscalYearExists { get; set; } = true;

    public bool IsFiscalYearOpen { get; set; } = true;

    public Dictionary<Guid, RequisitionFiscalYearInfo> FiscalYears { get; } = [];

    public Dictionary<Guid, RequisitionPpmpItem> PpmpItems { get; } = [];

    public Task<bool?> IsFiscalYearOpenAsync(
        Guid fiscalYearId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<bool?>(
            FiscalYearExists ? IsFiscalYearOpen : null);
    }

    public Task<RequisitionPpmpItem?> GetPpmpItemAsync(
        Guid ppmpItemId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(
            PpmpItems.TryGetValue(ppmpItemId, out var item)
                ? item
                : null);
    }

    public Task<IReadOnlyDictionary<Guid, RequisitionFiscalYearInfo>>
        GetFiscalYearsAsync(
            IReadOnlyCollection<Guid> fiscalYearIds,
            CancellationToken cancellationToken = default)
    {
        var ids = fiscalYearIds.ToHashSet();

        return Task.FromResult<
            IReadOnlyDictionary<Guid, RequisitionFiscalYearInfo>>(
            FiscalYears
                .Where(pair => ids.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value));
    }
}

internal sealed class FakeRequisitionInventoryService
    : IRequisitionInventoryService
{
    public Dictionary<Guid, RequisitionInventoryItem> Items { get; } = [];

    public Task<RequisitionInventoryItem?> GetItemAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(
            Items.TryGetValue(inventoryItemId, out var item)
                ? item
                : null);
    }

    public Task<IReadOnlyDictionary<Guid, RequisitionInventoryItem>>
        GetItemsAsync(
            IReadOnlyCollection<Guid> inventoryItemIds,
            CancellationToken cancellationToken = default)
    {
        var ids = inventoryItemIds.ToHashSet();

        return Task.FromResult<
            IReadOnlyDictionary<Guid, RequisitionInventoryItem>>(
            Items
                .Where(pair => ids.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value));
    }

    public Task<decimal?> GetAvailableQuantityAsync(
        Guid inventoryItemId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<decimal?>(0m);
    }
}

internal sealed class FakeAccessContextProvider(AccessContext? accessContext)
    : IAccessContextProvider
{
    public Task<AccessContext?> GetAsync(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(accessContext);
    }
}
