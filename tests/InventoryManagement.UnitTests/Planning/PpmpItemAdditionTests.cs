using BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;
using Planning.Application.Contracts;
using Planning.Application.DTOs.Ppmps;
using Planning.Application.Services.Ppmps;
using Planning.Domain.Entities;
using Planning.Domain.Enums;
using Planning.Infrastructure.Persistence;
using Planning.Infrastructure.Repositories;

namespace InventoryManagement.UnitTests.Planning;

public class PpmpItemAdditionTests
{
    [Fact]
    public async Task AddItemAsync_DraftPpmp_PersistsItemBudgetAndHistory()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var ppmp = await app.CreateDraftPpmpAsync();

        // Act
        var response = await app.Service.AddItemAsync(
            ppmp.Id,
            new AddPpmpItemRequest(app.InventoryItemId, 2m, 12.5m));

        // Assert
        Assert.NotNull(response);
        var item = Assert.Single(response.Items);
        Assert.Equal(2m, item.PlannedQuantity);
        Assert.Equal(12.5m, item.EstimatedUnitCost);
        Assert.Equal(25m, item.EstimatedTotalCost);
        Assert.Equal(25m, response.TotalEstimatedBudget);
        Assert.Contains(
            response.ApprovalHistory,
            history => history.Action == "ItemAdded");

        app.Db.ChangeTracker.Clear();

        var persisted = await app.Repository.GetByIdAsync(ppmp.Id);

        Assert.NotNull(persisted);
        Assert.Equal(25m, persisted.TotalEstimatedBudget);
        Assert.Single(persisted.Items);
        Assert.Contains(
            persisted.ApprovalHistory,
            history => history.Action == PpmpApprovalAction.ItemAdded);
    }

    [Fact]
    public async Task AddItemAsync_DuplicateInventoryItem_IsRejected()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var ppmp = await app.CreateDraftPpmpAsync();

        await app.Service.AddItemAsync(
            ppmp.Id,
            new AddPpmpItemRequest(app.InventoryItemId, 1m, 10m));

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.AddItemAsync(
                ppmp.Id,
                new AddPpmpItemRequest(app.InventoryItemId, 1m, 10m)));

        Assert.Contains("already included", exception.Message);
    }

    [Fact]
    public async Task AddItemAsync_SubmittedPpmp_IsRejected()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var ppmp = await app.CreateDraftPpmpAsync();

        await app.Service.AddItemAsync(
            ppmp.Id,
            new AddPpmpItemRequest(app.InventoryItemId, 1m, 10m));
        await app.Service.SubmitAsync(ppmp.Id);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.AddItemAsync(
                ppmp.Id,
                new AddPpmpItemRequest(
                    app.OtherInventoryItemId,
                    1m,
                    10m)));

        Assert.Contains("Only draft", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_AppendsUpdatedHistory()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var ppmp = await app.CreateDraftPpmpAsync();

        // Act
        var response = await app.Service.UpdateAsync(
            ppmp.Id,
            new UpdatePpmpRequest("PPMP-001-A", "Updated description"));

        // Assert
        Assert.NotNull(response);
        Assert.Equal("PPMP-001-A", response.Code);
        Assert.Contains(
            response.ApprovalHistory,
            history => history.Action == "Updated");

        app.Db.ChangeTracker.Clear();

        var persisted = await app.Repository.GetByIdAsync(ppmp.Id);

        Assert.NotNull(persisted);
        Assert.Contains(
            persisted.ApprovalHistory,
            history => history.Action == PpmpApprovalAction.Updated);
    }

    [Fact]
    public async Task UpdateItemAsync_RecalculatesBudgetAndAppendsHistory()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var ppmp = await app.CreateDraftPpmpAsync();

        var added = await app.Service.AddItemAsync(
            ppmp.Id,
            new AddPpmpItemRequest(app.InventoryItemId, 2m, 10m));

        var itemId = Assert.Single(added!.Items).Id;

        // Act
        var response = await app.Service.UpdateItemAsync(
            ppmp.Id,
            itemId,
            new UpdatePpmpItemRequest(3m, 7.5m));

        // Assert
        Assert.NotNull(response);
        Assert.Equal(22.5m, response.TotalEstimatedBudget);
        Assert.Contains(
            response.ApprovalHistory,
            history => history.Action == "ItemUpdated");
    }

    [Fact]
    public async Task RemoveItemAsync_RemovesItemAndZeroesBudget()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var ppmp = await app.CreateDraftPpmpAsync();

        var added = await app.Service.AddItemAsync(
            ppmp.Id,
            new AddPpmpItemRequest(app.InventoryItemId, 2m, 10m));

        var itemId = Assert.Single(added!.Items).Id;

        // Act
        var response = await app.Service.RemoveItemAsync(ppmp.Id, itemId);

        // Assert
        Assert.NotNull(response);
        Assert.Empty(response.Items);
        Assert.Equal(0m, response.TotalEstimatedBudget);
        Assert.Contains(
            response.ApprovalHistory,
            history => history.Action == "ItemRemoved");

        app.Db.ChangeTracker.Clear();

        var persisted = await app.Repository.GetByIdAsync(ppmp.Id);

        Assert.NotNull(persisted);
        Assert.Empty(persisted.Items);
    }

    [Fact]
    public async Task WorkflowActions_AppendHistoryForEveryTransition()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var ppmp = await app.CreateDraftPpmpAsync();

        await app.Service.AddItemAsync(
            ppmp.Id,
            new AddPpmpItemRequest(app.InventoryItemId, 1m, 10m));

        // Act
        await app.Service.SubmitAsync(ppmp.Id);
        await app.Service.ApproveAsync(ppmp.Id);
        await app.Service.ReturnForRevisionAsync(ppmp.Id);
        await app.Service.SubmitAsync(ppmp.Id);
        var response = await app.Service.RejectAsync(ppmp.Id);

        // Assert
        Assert.NotNull(response);

        var actions = response.ApprovalHistory
            .Select(history => history.Action)
            .ToArray();

        Assert.Equal("Rejected", response.Status);
        Assert.Contains("Created", actions);
        Assert.Contains("ItemAdded", actions);
        Assert.Contains("Submitted", actions);
        Assert.Contains("Approved", actions);
        Assert.Contains("ReturnedForRevision", actions);
        Assert.Contains("Rejected", actions);

        app.Db.ChangeTracker.Clear();

        var persisted = await app.Repository.GetByIdAsync(ppmp.Id);

        Assert.NotNull(persisted);
        Assert.Equal(
            actions.Length,
            persisted.ApprovalHistory.Count);
    }

    private sealed class PpmpTestApp : IAsyncDisposable
    {
        private PpmpTestApp(
            PlanningDbContext db,
            PpmpRepository repository,
            PpmpService service,
            FiscalYear fiscalYear,
            Guid departmentId,
            Guid inventoryItemId,
            Guid otherInventoryItemId)
        {
            Db = db;
            Repository = repository;
            Service = service;
            FiscalYear = fiscalYear;
            DepartmentId = departmentId;
            InventoryItemId = inventoryItemId;
            OtherInventoryItemId = otherInventoryItemId;
        }

        public PlanningDbContext Db { get; }

        public PpmpRepository Repository { get; }

        public PpmpService Service { get; }

        public FiscalYear FiscalYear { get; }

        public Guid DepartmentId { get; }

        public Guid InventoryItemId { get; }

        public Guid OtherInventoryItemId { get; }

        public static async Task<PpmpTestApp> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<PlanningDbContext>()
                .UseInMemoryDatabase($"planning-{Guid.NewGuid():N}")
                .Options;

            var db = new PlanningDbContext(options);
            var fiscalYear = new FiscalYear(
                "FY-2026",
                "Fiscal Year 2026",
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 12, 31));

            db.FiscalYears.Add(fiscalYear);
            await db.SaveChangesAsync();

            var departmentId = Guid.NewGuid();
            var inventoryItemId = Guid.NewGuid();
            var otherInventoryItemId = Guid.NewGuid();

            var repository = new PpmpRepository(db);
            var accessContext = new AccessContext(
                Guid.NewGuid(),
                Guid.NewGuid(),
                departmentId,
                []);
            var service = new PpmpService(
                repository,
                new FiscalYearRepository(db),
                new FakeDepartmentLookup(departmentId),
                new FakeInventoryLookup(
                    inventoryItemId,
                    otherInventoryItemId),
                new FakeEmployeeLookup(),
                new FakeUsageProvider(),
                new FakePpmpApprovalAccessProvider(),
                new FakeAccessContextProvider(accessContext));

            return new PpmpTestApp(
                db,
                repository,
                service,
                fiscalYear,
                departmentId,
                inventoryItemId,
                otherInventoryItemId);
        }

        public Task<PpmpResponse> CreateDraftPpmpAsync()
        {
            return Service.CreateAsync(new CreatePpmpRequest(
                FiscalYear.Id,
                DepartmentId,
                "PPMP-001",
                null));
        }

        public ValueTask DisposeAsync()
        {
            return Db.DisposeAsync();
        }
    }

    private sealed class FakeDepartmentLookup(Guid departmentId)
        : IPlanningDepartmentLookup
    {
        public Task<PlanningDepartmentInfo?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<PlanningDepartmentInfo?>(
                id == departmentId
                    ? new PlanningDepartmentInfo(
                        departmentId,
                        "DEPT-01",
                        "Department",
                        true)
                    : null);
        }
    }

    private sealed class FakeInventoryLookup
        : IPlanningInventoryLookup
    {
        private readonly Dictionary<Guid, PlanningInventoryItemInfo> _items;

        public FakeInventoryLookup(
            Guid inventoryItemId,
            Guid otherInventoryItemId)
        {
            _items = new[]
            {
                CreateItem(inventoryItemId, "ITEM-001"),
                CreateItem(otherInventoryItemId, "ITEM-002")
            }.ToDictionary(item => item.Id);
        }

        public Task<PlanningInventoryItemInfo?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                _items.GetValueOrDefault(id));
        }

        public Task<IReadOnlyDictionary<Guid, PlanningInventoryItemInfo>>
            GetByIdsAsync(
                IReadOnlyCollection<Guid> inventoryItemIds,
                CancellationToken cancellationToken = default)
        {
            IReadOnlyDictionary<Guid, PlanningInventoryItemInfo> result =
                inventoryItemIds
                    .Where(_items.ContainsKey)
                    .ToDictionary(id => id, id => _items[id]);

            return Task.FromResult(result);
        }

        private static PlanningInventoryItemInfo CreateItem(
            Guid id,
            string code)
        {
            return new PlanningInventoryItemInfo(
                id,
                code,
                $"{code} name",
                true,
                Guid.NewGuid(),
                "PCS",
                "Pieces",
                true);
        }
    }

    private sealed class FakeEmployeeLookup : IPlanningEmployeeLookup
    {
        public Task<IReadOnlyDictionary<Guid, PlanningEmployeeInfo>>
            GetByIdsAsync(
                IReadOnlyCollection<Guid> employeeIds,
                CancellationToken cancellationToken = default)
        {
            IReadOnlyDictionary<Guid, PlanningEmployeeInfo> result =
                new Dictionary<Guid, PlanningEmployeeInfo>();

            return Task.FromResult(result);
        }
    }

    private sealed class FakeUsageProvider : IPpmpUsageProvider
    {
        public Task<IReadOnlyDictionary<Guid, PpmpItemUsageInfo>>
            GetUsageAsync(
                IReadOnlyCollection<Guid> ppmpItemIds,
                CancellationToken cancellationToken = default)
        {
            IReadOnlyDictionary<Guid, PpmpItemUsageInfo> result =
                new Dictionary<Guid, PpmpItemUsageInfo>();

            return Task.FromResult(result);
        }
    }

    private sealed class FakeAccessContextProvider(AccessContext? accessContext)
        : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(accessContext);
        }
    }
}
