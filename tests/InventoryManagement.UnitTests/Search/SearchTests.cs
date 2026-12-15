using System.Reflection;
using BuildingBlocks.Application.Security;
using Delivery.Application.DTOs;
using Delivery.Application.Interfaces;
using Delivery.Application.Search;
using Delivery.Infrastructure.Persistence;
using Delivery.Infrastructure.Persistence.Repositories;
using Inventory.Application.Search;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Navigation.Application.DTOs;
using Navigation.Application.Interfaces;
using Organization.Application.Search;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Repositories;
using Planning.Application.Search;
using Planning.Domain.Entities;
using Planning.Infrastructure.Persistence;
using Planning.Infrastructure.Repositories;
using Requisitions.Application.Search;
using Requisitions.Domain.Entities;
using Requisitions.Infrastructure.Persistence;
using Requisitions.Infrastructure.Persistence.Repositories;
using Search.Application.DTOs;
using Search.Application.Interfaces;
using Search.Application.Services;
using Search.Presentation.Controllers;
using DeliveryEntity = global::Delivery.Domain.Entities.Delivery;

namespace InventoryManagement.UnitTests.Search;

public class SearchControllerTests
{
    [Fact]
    public void Controller_RequiresAuthentication_AndNoNewPermissionPolicy()
    {
        var controllerAuthorize = typeof(SearchController)
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(controllerAuthorize);
        Assert.Null(controllerAuthorize!.Policy);

        var methodAuthorize = typeof(SearchController)
            .GetMethod(nameof(SearchController.Search))!
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.Null(methodAuthorize);
    }

    [Theory]
    [InlineData("", 10)]
    [InlineData("a", 10)]
    [InlineData("  a  ", 10)]
    public async Task Search_RejectsTooShortQuery(string query, int limit)
    {
        var controller = new SearchController(new StubSearchService());

        var result = await controller.Search(query, limit, CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task Search_RejectsTooLongQuery()
    {
        var controller = new SearchController(new StubSearchService());

        var result = await controller.Search(new string('a', 101), 10, CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(26)]
    public async Task Search_RejectsLimitOutsideRange(int limit)
    {
        var controller = new SearchController(new StubSearchService());

        var result = await controller.Search("item", limit, CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result.Result);
    }

    [Fact]
    public async Task Search_ReturnsServiceResult_AndTrimsQuery()
    {
        var service = new StubSearchService();
        var controller = new SearchController(service);

        var result = await controller.Search("  laptop  ", 10, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var response = Assert.IsType<SearchResponse>(ok.Value);
        Assert.Equal("laptop", service.LastQuery);
        Assert.Equal("laptop", response.Query);
    }

    private sealed class StubSearchService : ISearchService
    {
        public string? LastQuery { get; private set; }

        public Task<SearchResponse> SearchAsync(
            string query,
            int limit,
            CancellationToken cancellationToken = default)
        {
            LastQuery = query;
            return Task.FromResult(new SearchResponse(query, []));
        }
    }
}

public class SearchServiceTests
{
    private static readonly Guid EmployeeId = Guid.NewGuid();
    private static readonly Guid DepartmentId = Guid.NewGuid();

    [Fact]
    public async Task Search_WithoutAccessContext_ReturnsEmpty_AndCallsNoSource()
    {
        var context = new SearchContext(access: null);

        var response = await context.Service.SearchAsync("laptop", 10);

        Assert.Empty(response.Items);
        Assert.False(context.Inventory.Called);
        Assert.False(context.Menus.Called);
        Assert.False(context.Requisitions.Called);
    }

    [Fact]
    public async Task Search_OnlyQueriesSourcesAllowedByPermissions()
    {
        var access = Access("inventory.items.read");
        var context = new SearchContext(access);

        var response = await context.Service.SearchAsync("laptop", 10);

        var item = Assert.Single(response.Items);
        Assert.Equal("inventory-item", item.Type);
        Assert.True(context.Inventory.Called);
        Assert.False(context.Requisitions.Called);
        Assert.False(context.Deliveries.Called);
        Assert.False(context.Employees.Called);
        Assert.False(context.Departments.Called);
        Assert.False(context.Ppmps.Called);
        Assert.False(context.Menus.Called);
    }

    [Fact]
    public async Task Search_PagesReuseVisibleMenus_AndSkipGroupingWithoutRoute()
    {
        var access = Access("navigation.menus.read");
        var context = new SearchContext(access);

        var parent = Menu("Inventory", "Inventory", null, parentId: null, order: 1);
        context.Menus.Items =
        [
            parent,
            Menu("Inventory Items", "Inventory Items", "/inventory/items", parent.Id, 1),
            Menu("Employees", "Employees", "/organization/employees", null, 2)
        ];

        var response = await context.Service.SearchAsync("inventory", 10);

        var page = Assert.Single(response.Items);
        Assert.Equal("page", page.Type);
        Assert.Equal("Inventory Items", page.Title);
        Assert.Equal("Inventory / Inventory Items", page.Description);
        Assert.Equal("/inventory/items", page.Route);
        Assert.True(context.Menus.Called);
    }

    [Fact]
    public async Task Search_RejectsExternalMenuRoute()
    {
        var access = Access("navigation.menus.read");
        var context = new SearchContext(access);
        context.Menus.Items =
        [
            Menu("External", "External Link", "https://example.com", null, 1)
        ];

        var response = await context.Service.SearchAsync("external", 10);

        Assert.Empty(response.Items);
    }

    [Fact]
    public async Task Search_AppliesLimitAcrossAllSources()
    {
        var access = Access(
            "navigation.menus.read",
            "inventory.items.read",
            "requisitions.read");
        var context = new SearchContext(access);
        context.Menus.Items =
        [
            Menu("Inventory", "Inventory", "/inventory/items", null, 1)
        ];

        var response = await context.Service.SearchAsync("lap", 2);

        Assert.Equal(2, response.Items.Count);
    }

    [Fact]
    public async Task Search_UsesDepartmentScope_UnlessGlobalAccess()
    {
        var scoped = new SearchContext(Access("requisitions.read"));
        await scoped.Service.SearchAsync("cs", 10);

        Assert.Equal(DepartmentId, scoped.Requisitions.LastDepartmentId);
        Assert.False(scoped.Requisitions.LastHasGlobalAccess);

        var global = new SearchContext(
            Access(["requisitions.read", AccessPermissions.DataGlobalRead]));
        await global.Service.SearchAsync("cs", 10);

        Assert.Null(global.Requisitions.LastDepartmentId);
        Assert.True(global.Requisitions.LastHasGlobalAccess);
    }

    [Fact]
    public async Task Search_ReturnsRecordsFromEveryAuthorizedModule()
    {
        var access = Access(
            "inventory.items.read",
            "requisitions.read",
            "deliveries.read",
            "employees.read",
            "departments.read",
            "planning.ppmp.read");
        var context = new SearchContext(access);

        var response = await context.Service.SearchAsync("x", 20);

        Assert.Contains(response.Items, item =>
            item.Type == "inventory-item" && item.Route == "/inventory/items");
        Assert.Contains(response.Items, item =>
            item.Type == "requisition"
            && item.Route == $"/requisitions/{context.Requisitions.Results[0].Id}");
        Assert.Contains(response.Items, item =>
            item.Type == "delivery" && item.Route == "/deliveries");
        Assert.Contains(response.Items, item =>
            item.Type == "employee"
            && item.Route == $"/organization/employees?employeeId={context.Employees.Results[0].Id}");
        Assert.Contains(response.Items, item =>
            item.Type == "department" && item.Route == "/organization/departments");
        Assert.Contains(response.Items, item =>
            item.Type == "ppmp"
            && item.Route == $"/planning/ppmps/{context.Ppmps.Results[0].Id}");
    }

    [Fact]
    public async Task Search_PropagatesCancellationToken()
    {
        var access = Access("inventory.items.read");
        var context = new SearchContext(access);
        using var cancellationTokenSource = new CancellationTokenSource();
        var token = cancellationTokenSource.Token;

        await context.Service.SearchAsync("laptop", 10, token);

        Assert.Equal(token, context.Inventory.LastCancellationToken);
    }

    private static AccessContext Access(params string[] permissions)
    {
        return new AccessContext(
            Guid.NewGuid(),
            EmployeeId,
            DepartmentId,
            permissions);
    }

    private static MenuItemResponse Menu(
        string name,
        string label,
        string? route,
        Guid? parentId,
        int order)
    {
        return new MenuItemResponse(
            Guid.NewGuid(),
            name,
            label,
            route,
            null,
            parentId,
            order,
            true,
            DateTimeOffset.UtcNow,
            null);
    }

    private sealed class SearchContext
    {
        public SearchContext(AccessContext? access)
        {
            Menus = new StubMenus();
            Inventory = new StubInventory();
            Requisitions = new StubRequisitions();
            Deliveries = new StubDeliveries();
            Employees = new StubEmployees();
            Departments = new StubDepartments();
            Ppmps = new StubPpmps();

            Service = new SearchService(
                new StubAccessContextProvider(access),
                Menus,
                Inventory,
                Requisitions,
                Deliveries,
                Employees,
                Departments,
                Ppmps);
        }

        public StubMenus Menus { get; }
        public StubInventory Inventory { get; }
        public StubRequisitions Requisitions { get; }
        public StubDeliveries Deliveries { get; }
        public StubEmployees Employees { get; }
        public StubDepartments Departments { get; }
        public StubPpmps Ppmps { get; }
        public SearchService Service { get; }
    }

    private sealed class StubAccessContextProvider(AccessContext? access)
        : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(access);
    }

    private sealed class StubMenus : IGroupMenuVisibilityService
    {
        public bool Called { get; private set; }
        public IReadOnlyList<MenuItemResponse> Items { get; set; } = [];

        public Task<IReadOnlyList<MenuItemResponse>> GetVisibleMenuItemsAsync(
            Guid employeeId,
            CancellationToken cancellationToken = default)
        {
            Called = true;
            Assert.Equal(EmployeeId, employeeId);
            return Task.FromResult(Items);
        }
    }

    private sealed class StubInventory : IInventoryItemSearchQuery
    {
        public bool Called { get; private set; }
        public CancellationToken LastCancellationToken { get; private set; }
        public IReadOnlyList<InventoryItemSearchResult> Results { get; set; } =
        [
            new InventoryItemSearchResult(
                Guid.NewGuid(), "IT-001", "000001", "Laptop", "Electronics", true)
        ];

        public Task<IReadOnlyList<InventoryItemSearchResult>> SearchAsync(
            string query,
            int limit,
            CancellationToken cancellationToken = default)
        {
            Called = true;
            LastCancellationToken = cancellationToken;
            return Task.FromResult(Results);
        }
    }

    private sealed class StubRequisitions : IRequisitionSearchQuery
    {
        public bool Called { get; private set; }
        public Guid? LastDepartmentId { get; private set; }
        public bool LastHasGlobalAccess { get; private set; }
        public IReadOnlyList<RequisitionSearchResult> Results { get; set; } =
        [
            new RequisitionSearchResult(
                Guid.NewGuid(), "CS-26-01-001", "Office supplies", "Draft", DepartmentId)
        ];

        public Task<IReadOnlyList<RequisitionSearchResult>> SearchAsync(
            string query,
            Guid? departmentId,
            bool hasGlobalAccess,
            int limit,
            CancellationToken cancellationToken = default)
        {
            Called = true;
            LastDepartmentId = departmentId;
            LastHasGlobalAccess = hasGlobalAccess;
            return Task.FromResult(Results);
        }

        public Task<IReadOnlyDictionary<Guid, RequisitionReference>> GetReferencesAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyDictionary<Guid, RequisitionReference>>(
                new Dictionary<Guid, RequisitionReference>());
    }

    private sealed class StubDeliveries : IDeliverySearchQuery
    {
        public bool Called { get; private set; }
        public Guid? LastDepartmentId { get; private set; }
        public bool LastHasGlobalAccess { get; private set; }
        public IReadOnlyList<DeliverySearchResult> Results { get; set; } =
        [
            new DeliverySearchResult(
                Guid.NewGuid(), "DR-001", Guid.NewGuid(), "CS-26-01-001", "Preparing", null)
        ];

        public Task<IReadOnlyList<DeliverySearchResult>> SearchAsync(
            string query,
            Guid? departmentId,
            bool hasGlobalAccess,
            int limit,
            CancellationToken cancellationToken = default)
        {
            Called = true;
            LastDepartmentId = departmentId;
            LastHasGlobalAccess = hasGlobalAccess;
            return Task.FromResult(Results);
        }
    }

    private sealed class StubEmployees : IEmployeeSearchQuery
    {
        public bool Called { get; private set; }
        public IReadOnlyList<EmployeeSearchResult> Results { get; set; } =
        [
            new EmployeeSearchResult(
                Guid.NewGuid(), "EMP-001", "Maria Santos", DepartmentId, "Administration", true)
        ];

        public Task<IReadOnlyList<EmployeeSearchResult>> SearchAsync(
            string query,
            Guid? departmentId,
            bool hasGlobalAccess,
            int limit,
            CancellationToken cancellationToken = default)
        {
            Called = true;
            return Task.FromResult(Results);
        }
    }

    private sealed class StubDepartments : IDepartmentSearchQuery
    {
        public bool Called { get; private set; }
        public IReadOnlyList<DepartmentSearchResult> Results { get; set; } =
        [
            new DepartmentSearchResult(Guid.NewGuid(), "ADMIN", "Administration", true)
        ];

        public Task<IReadOnlyList<DepartmentSearchResult>> SearchAsync(
            string query,
            int limit,
            CancellationToken cancellationToken = default)
        {
            Called = true;
            return Task.FromResult(Results);
        }
    }

    private sealed class StubPpmps : IPpmpSearchQuery
    {
        public bool Called { get; private set; }
        public IReadOnlyList<PpmpSearchResult> Results { get; set; } =
        [
            new PpmpSearchResult(Guid.NewGuid(), "PPMP-2026-001", "Office supplies", "Draft")
        ];

        public Task<IReadOnlyList<PpmpSearchResult>> SearchAsync(
            string query,
            Guid? departmentId,
            bool hasGlobalAccess,
            int limit,
            CancellationToken cancellationToken = default)
        {
            Called = true;
            return Task.FromResult(Results);
        }
    }
}

public class ModuleSearchQueryTests
{
    private static readonly Guid DepartmentA = Guid.NewGuid();
    private static readonly Guid DepartmentB = Guid.NewGuid();

    [Fact]
    public async Task InventorySearch_MatchesCodeNameAndCategory_AndRespectsLimit()
    {
        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseInMemoryDatabase($"inventory-search-{Guid.NewGuid():N}")
            .Options;
        await using var context = new InventoryDbContext(options);

        var category = new InventoryCategory("ELEC", "Electronics");
        var otherCategory = new InventoryCategory("FURN", "Furniture");
        context.InventoryCategories.AddRange(category, otherCategory);
        context.InventoryItems.AddRange(
            new InventoryItem("IT-001", "000001", "Laptop", category.Id, Guid.NewGuid()),
            new InventoryItem("IT-002", "000002", "Desktop Computer", category.Id, Guid.NewGuid()),
            new InventoryItem("FN-001", "000003", "Office Chair", otherCategory.Id, Guid.NewGuid()));
        await context.SaveChangesAsync();

        var query = new InventoryItemSearchQuery(context);

        var byName = await query.SearchAsync("laptop", 10);
        Assert.Equal("Laptop", Assert.Single(byName).Name);

        var byCode = await query.SearchAsync("FN-001", 10);
        Assert.Equal("Office Chair", Assert.Single(byCode).Name);

        var byCategory = await query.SearchAsync("electronics", 10);
        Assert.Equal(2, byCategory.Count);

        var limited = await query.SearchAsync("electronics", 1);
        Assert.Single(limited);
    }

    [Fact]
    public async Task RequisitionSearch_MatchesNumberOrPurpose_AndScopesToDepartment()
    {
        var options = new DbContextOptionsBuilder<RequisitionsDbContext>()
            .UseInMemoryDatabase($"requisition-search-{Guid.NewGuid():N}")
            .Options;
        await using var context = new RequisitionsDbContext(options);

        var own = CreateRequisition(DepartmentA, "CS-26-01-001", "Office supplies");
        var foreign = CreateRequisition(DepartmentB, "CS-26-01-002", "Cleaning supplies");
        context.Requisitions.AddRange(own, foreign);
        await context.SaveChangesAsync();

        var query = new RequisitionSearchQuery(context);

        var scoped = await query.SearchAsync("supplies", DepartmentA, false, 10);
        Assert.Equal("CS-26-01-001", Assert.Single(scoped).RequisitionNumber);

        var noDepartment = await query.SearchAsync("supplies", null, false, 10);
        Assert.Empty(noDepartment);

        var global = await query.SearchAsync("supplies", DepartmentA, true, 10);
        Assert.Equal(2, global.Count);

        var byNumber = await query.SearchAsync("cs-26-01-002", DepartmentA, false, 10);
        Assert.Empty(byNumber);

        var references = await query.GetReferencesAsync([own.Id, foreign.Id]);
        Assert.Equal("CS-26-01-001", references[own.Id].RequisitionNumber);
        Assert.Equal(DepartmentB, references[foreign.Id].DepartmentId);
    }

    [Fact]
    public async Task DeliverySearch_MatchesDeliveryOrRequisitionNumber_AndScopesByDepartment()
    {
        var options = new DbContextOptionsBuilder<DeliveryDbContext>()
            .UseInMemoryDatabase($"delivery-search-{Guid.NewGuid():N}")
            .Options;
        await using var context = new DeliveryDbContext(options);

        var ownRequisitionId = Guid.NewGuid();
        var foreignRequisitionId = Guid.NewGuid();
        var own = new DeliveryEntity(
            "DR-2026-001", ownRequisitionId, Guid.NewGuid());
        var foreign = new DeliveryEntity(
            "DR-2026-002", foreignRequisitionId, Guid.NewGuid());
        context.Deliveries.AddRange(own, foreign);
        await context.SaveChangesAsync();

        var lookup = new FakeRequisitionDeliveryLookup();
        lookup.Requisitions[ownRequisitionId] = new RequisitionDeliverySource(
            ownRequisitionId, "CS-26-01-001", "Approved", DepartmentA, []);
        lookup.Requisitions[foreignRequisitionId] = new RequisitionDeliverySource(
            foreignRequisitionId, "CS-26-01-002", "Approved", DepartmentB, []);

        var query = new DeliverySearchQuery(context, lookup);

        var scoped = await query.SearchAsync("DR-2026", DepartmentA, false, 10);
        Assert.Equal("DR-2026-001", Assert.Single(scoped).DeliveryNumber);
        Assert.Equal("CS-26-01-001", scoped[0].RequisitionNumber);

        var noDepartment = await query.SearchAsync("DR-2026", null, false, 10);
        Assert.Empty(noDepartment);

        var global = await query.SearchAsync("DR-2026", DepartmentA, true, 10);
        Assert.Equal(2, global.Count);

        // Match the related requisition number of the foreign delivery.
        var byRequisitionNumber = await query.SearchAsync(
            "CS-26-01-002", DepartmentA, true, 10);
        Assert.Equal("DR-2026-002", Assert.Single(byRequisitionNumber).DeliveryNumber);
    }

    [Fact]
    public async Task OrganizationSearch_MatchesAndScopesEmployees_AndMatchesDepartments()
    {
        var options = new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseInMemoryDatabase($"organization-search-{Guid.NewGuid():N}")
            .Options;
        await using var context = new OrganizationDbContext(options);

        var deptA = new Department("ADMIN", "Administration");
        var deptB = new Department("FIN", "Finance");
        context.Departments.AddRange(deptA, deptB);
        context.Employees.AddRange(
            new Employee("EMP-001", "Maria", "Santos", deptA.Id),
            new Employee("EMP-002", "Juan", "Dela Cruz", deptB.Id));
        await context.SaveChangesAsync();

        var employeeQuery = new EmployeeSearchQuery(context);
        var departmentQuery = new DepartmentSearchQuery(context);

        var scoped = await employeeQuery.SearchAsync("emp", deptA.Id, false, 10);
        Assert.Equal("Maria Santos", Assert.Single(scoped).FullName);
        Assert.Equal("Administration", scoped[0].DepartmentName);

        var global = await employeeQuery.SearchAsync("emp", deptA.Id, true, 10);
        Assert.Equal(2, global.Count);

        var noDepartment = await employeeQuery.SearchAsync("emp", null, false, 10);
        Assert.Empty(noDepartment);

        var byDepartmentName = await employeeQuery.SearchAsync("finance", deptA.Id, true, 10);
        Assert.Equal("Juan Dela Cruz", Assert.Single(byDepartmentName).FullName);

        var departments = await departmentQuery.SearchAsync("fin", 10);
        Assert.Equal("FIN", Assert.Single(departments).Code);
    }

    [Fact]
    public async Task PpmpSearch_MatchesCodeOrDescription_AndScopesToDepartment()
    {
        var options = new DbContextOptionsBuilder<PlanningDbContext>()
            .UseInMemoryDatabase($"planning-search-{Guid.NewGuid():N}")
            .Options;
        await using var context = new PlanningDbContext(options);

        var fiscalYearId = Guid.NewGuid();
        context.Ppmps.AddRange(
            new Ppmp(fiscalYearId, DepartmentA, "PPMP-2026-A", "Office equipment"),
            new Ppmp(fiscalYearId, DepartmentB, "PPMP-2026-B", "Cleaning equipment"));
        await context.SaveChangesAsync();

        var query = new PpmpSearchQuery(context);

        var scoped = await query.SearchAsync("equipment", DepartmentA, false, 10);
        Assert.Equal("PPMP-2026-A", Assert.Single(scoped).Code);

        var noDepartment = await query.SearchAsync("equipment", null, false, 10);
        Assert.Empty(noDepartment);

        var global = await query.SearchAsync("equipment", DepartmentA, true, 10);
        Assert.Equal(2, global.Count);

        var byCode = await query.SearchAsync("ppmp-2026-b", DepartmentA, true, 10);
        Assert.Equal("PPMP-2026-B", Assert.Single(byCode).Code);
    }

    private static Requisition CreateRequisition(
        Guid departmentId,
        string number,
        string purpose)
    {
        var requisition = new Requisition(
            Guid.NewGuid(),
            departmentId,
            Guid.NewGuid(),
            purpose);
        requisition.AssignRequisitionNumber(number);
        return requisition;
    }

    private sealed class FakeRequisitionDeliveryLookup : IRequisitionDeliveryLookup
    {
        public Dictionary<Guid, RequisitionDeliverySource> Requisitions { get; } = [];

        public Task<RequisitionDeliverySource?> GetRequisitionAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default)
        {
            Requisitions.TryGetValue(requisitionId, out var requisition);
            return Task.FromResult(requisition);
        }

        public Task<IReadOnlyDictionary<Guid, RequisitionDeliverySource>> GetRequisitionsAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default)
        {
            var result = requisitionIds
                .Where(Requisitions.ContainsKey)
                .ToDictionary(id => id, id => Requisitions[id]);
            return Task.FromResult<IReadOnlyDictionary<Guid, RequisitionDeliverySource>>(result);
        }

        public Task<IReadOnlyCollection<RequisitionDeliverySource>> SearchRequisitionsAsync(
            string query,
            int limit,
            CancellationToken cancellationToken = default)
        {
            var term = query.Trim().ToLowerInvariant();
            var matches = Requisitions.Values
                .Where(requisition => requisition.RequisitionNumber
                    .ToLowerInvariant()
                    .Contains(term))
                .Take(limit)
                .ToArray();
            return Task.FromResult<IReadOnlyCollection<RequisitionDeliverySource>>(matches);
        }
    }
}
