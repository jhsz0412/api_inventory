using BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;
using Planning.Application.Contracts;
using Planning.Application.DTOs.Ppmps;
using Planning.Application.Services.Ppmps;
using Planning.Domain.Entities;
using Planning.Infrastructure.Persistence;
using Planning.Infrastructure.Repositories;

namespace InventoryManagement.UnitTests.Planning;

public class PpmpDepartmentVisibilityTests
{
    [Fact]
    public async Task GetAllAsync_StandardUser_ReturnsOnlyOwnDepartmentPpmps()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var ownPpmp = await app.SeedPpmpAsync(
            app.OwnDepartmentId, "PPMP-OWN");
        var otherPpmp = await app.SeedPpmpAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.GetAllAsync(new PpmpFilterRequest());

        // Assert
        Assert.Equal(ownPpmp.Id, Assert.Single(result).Id);
        Assert.DoesNotContain(result, ppmp => ppmp.Id == otherPpmp.Id);
    }

    [Fact]
    public async Task GetAllAsync_StandardUser_RequestingOtherDepartment_ReturnsEmpty()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        await app.SeedPpmpAsync(app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.GetAllAsync(
            new PpmpFilterRequest(DepartmentId: app.OtherDepartmentId));

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task GetAllAsync_GlobalRead_ReturnsAllDepartments()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var ownPpmp = await app.SeedPpmpAsync(
            app.OwnDepartmentId, "PPMP-OWN");
        var otherPpmp = await app.SeedPpmpAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(
                app.OwnDepartmentId,
                AccessPermissions.DataGlobalRead));

        // Act
        var result = await service.GetAllAsync(new PpmpFilterRequest());

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Contains(result, ppmp => ppmp.Id == ownPpmp.Id);
        Assert.Contains(result, ppmp => ppmp.Id == otherPpmp.Id);
    }

    [Fact]
    public async Task GetAllAsync_GlobalRead_CanFilterByDepartment()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        await app.SeedPpmpAsync(app.OwnDepartmentId, "PPMP-OWN");
        var otherPpmp = await app.SeedPpmpAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(
                app.OwnDepartmentId,
                AccessPermissions.DataGlobalRead));

        // Act
        var result = await service.GetAllAsync(
            new PpmpFilterRequest(DepartmentId: app.OtherDepartmentId));

        // Assert
        Assert.Equal(otherPpmp.Id, Assert.Single(result).Id);
    }

    [Fact]
    public async Task GetAllAsync_MissingAccessContext_ReturnsEmpty()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        await app.SeedPpmpAsync(app.OwnDepartmentId, "PPMP-OWN");

        var service = app.CreateService(accessContext: null);

        // Act
        var result = await service.GetAllAsync(new PpmpFilterRequest());

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task GetAllAsync_NullDepartmentWithoutGlobalRead_ReturnsEmpty()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        await app.SeedPpmpAsync(app.OwnDepartmentId, "PPMP-OWN");

        var service = app.CreateService(
            CreateAccessContext(departmentId: null));

        // Act
        var result = await service.GetAllAsync(new PpmpFilterRequest());

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public async Task GetByIdAsync_OwnDepartment_ReturnsPpmp()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var ownPpmp = await app.SeedPpmpAsync(
            app.OwnDepartmentId, "PPMP-OWN");

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.GetByIdAsync(ownPpmp.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(ownPpmp.Id, result.Id);
    }

    [Fact]
    public async Task GetByIdAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.GetByIdAsync(otherPpmp.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetByIdAsync_GlobalRead_ReturnsOtherDepartmentPpmp()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(
                app.OwnDepartmentId,
                AccessPermissions.DataGlobalRead));

        // Act
        var result = await service.GetByIdAsync(otherPpmp.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(otherPpmp.Id, result.Id);
    }

    [Fact]
    public async Task GetByIdAsync_AssignedApproverOtherDepartment_ReturnsPpmp()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId),
            isAssignedApprover: true);

        // Act
        var result = await service.GetByIdAsync(otherPpmp.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(otherPpmp.Id, result.Id);
    }

    [Fact]
    public async Task GetByIdAsync_UnassignedEmployeeOtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId),
            isAssignedApprover: false);

        // Act
        var result = await service.GetByIdAsync(otherPpmp.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetByIdAsync_MissingAccessContext_ReturnsNull()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var ownPpmp = await app.SeedPpmpAsync(
            app.OwnDepartmentId, "PPMP-OWN");

        var service = app.CreateService(accessContext: null);

        // Act
        var result = await service.GetByIdAsync(ownPpmp.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetByIdAsync_NullDepartmentWithoutGlobalRead_ReturnsNull()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var ownPpmp = await app.SeedPpmpAsync(
            app.OwnDepartmentId, "PPMP-OWN");

        var service = app.CreateService(
            CreateAccessContext(departmentId: null));

        // Act
        var result = await service.GetByIdAsync(ownPpmp.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetUtilizationAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpWithItemAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.GetUtilizationAsync(otherPpmp.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task GetUtilizationAsync_GlobalRead_ReturnsOtherDepartmentUtilization()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpWithItemAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(
                app.OwnDepartmentId,
                AccessPermissions.DataGlobalRead));

        // Act
        var result = await service.GetUtilizationAsync(otherPpmp.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(otherPpmp.Id, result.PpmpId);
    }

    [Fact]
    public async Task GetItemUtilizationAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpWithItemAsync(
            app.OtherDepartmentId, "PPMP-OTHER");
        var itemId = Assert.Single(otherPpmp.Items).Id;

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.GetItemUtilizationAsync(
            otherPpmp.Id, itemId);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task UpdateAsync_OtherDepartment_ReturnsNullAndDoesNotChangeRecord()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.UpdateAsync(
            otherPpmp.Id,
            new UpdatePpmpRequest("PPMP-CHANGED", "Changed"));

        // Assert
        Assert.Null(result);
        Assert.Equal("PPMP-OTHER", otherPpmp.Code);
    }

    [Fact]
    public async Task UpdateAsync_GlobalReadWithoutWriteScope_IsStillDenied()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(
                app.OwnDepartmentId,
                AccessPermissions.DataGlobalRead));

        // Act
        var result = await service.UpdateAsync(
            otherPpmp.Id,
            new UpdatePpmpRequest("PPMP-CHANGED", "Changed"));

        // Assert
        Assert.Null(result);
        Assert.Equal("PPMP-OTHER", otherPpmp.Code);
    }

    [Fact]
    public async Task SubmitAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpWithItemAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.SubmitAsync(otherPpmp.Id);

        // Assert
        Assert.Null(result);
        Assert.Equal("Draft", otherPpmp.Status.ToString());
    }

    [Fact]
    public async Task ApproveAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpWithItemAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.ApproveAsync(otherPpmp.Id);

        // Assert
        Assert.Null(result);
        Assert.Equal("Draft", otherPpmp.Status.ToString());
    }

    [Fact]
    public async Task ReturnForRevisionAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpWithItemAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.ReturnForRevisionAsync(otherPpmp.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task RejectAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpWithItemAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.RejectAsync(otherPpmp.Id);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task AddItemAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpAsync(
            app.OtherDepartmentId, "PPMP-OTHER");

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.AddItemAsync(
            otherPpmp.Id,
            new AddPpmpItemRequest(app.InventoryItemId, 1m, 10m));

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task UpdateItemAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpWithItemAsync(
            app.OtherDepartmentId, "PPMP-OTHER");
        var itemId = Assert.Single(otherPpmp.Items).Id;

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.UpdateItemAsync(
            otherPpmp.Id,
            itemId,
            new UpdatePpmpItemRequest(5m, 20m));

        // Assert
        Assert.Null(result);
        Assert.Equal(2m, Assert.Single(otherPpmp.Items).PlannedQuantity);
    }

    [Fact]
    public async Task RemoveItemAsync_OtherDepartment_ReturnsNull()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpWithItemAsync(
            app.OtherDepartmentId, "PPMP-OTHER");
        var itemId = Assert.Single(otherPpmp.Items).Id;

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.RemoveItemAsync(
            otherPpmp.Id, itemId);

        // Assert
        Assert.Null(result);
        Assert.Single(otherPpmp.Items);
    }

    [Fact]
    public async Task CreateAsync_OwnDepartment_CreatesPpmp()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.CreateAsync(new CreatePpmpRequest(
            app.FiscalYear.Id,
            app.OwnDepartmentId,
            "PPMP-NEW",
            "New PPMP"));

        // Assert
        Assert.Equal(app.OwnDepartmentId, result.DepartmentId);
        Assert.Equal("Draft", result.Status);
        Assert.Contains(
            result.ApprovalHistory,
            history => history.Action == "Created");
    }

    [Fact]
    public async Task CreateAsync_OtherDepartment_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act and assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.CreateAsync(new CreatePpmpRequest(
                app.FiscalYear.Id,
                app.OtherDepartmentId,
                "PPMP-OTHER",
                null)));
    }

    [Fact]
    public async Task CreateAsync_GlobalReadWithoutWriteScope_IsStillDenied()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();

        var service = app.CreateService(
            CreateAccessContext(
                app.OwnDepartmentId,
                AccessPermissions.DataGlobalRead));

        // Act and assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.CreateAsync(new CreatePpmpRequest(
                app.FiscalYear.Id,
                app.OtherDepartmentId,
                "PPMP-OTHER",
                null)));
    }

    [Fact]
    public async Task CreateAsync_MissingAccessContext_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();

        var service = app.CreateService(accessContext: null);

        // Act and assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.CreateAsync(new CreatePpmpRequest(
                app.FiscalYear.Id,
                app.OwnDepartmentId,
                "PPMP-NEW",
                null)));
    }

    [Fact]
    public async Task CreateAsync_NullDepartmentWithoutGlobalRead_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();

        var service = app.CreateService(
            CreateAccessContext(departmentId: null));

        // Act and assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.CreateAsync(new CreatePpmpRequest(
                app.FiscalYear.Id,
                app.OwnDepartmentId,
                "PPMP-NEW",
                null)));
    }

    [Fact]
    public async Task GetItemAvailabilityAsync_RemainsUnscopedForCrossModuleContract()
    {
        // Arrange
        await using var app = await PpmpTestApp.CreateAsync();
        var otherPpmp = await app.SeedPpmpWithItemAsync(
            app.OtherDepartmentId, "PPMP-OTHER");
        var itemId = Assert.Single(otherPpmp.Items).Id;

        var service = app.CreateService(
            CreateAccessContext(app.OwnDepartmentId));

        // Act
        var result = await service.GetItemAvailabilityAsync(itemId);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(otherPpmp.DepartmentId, result.DepartmentId);
    }

    private static AccessContext CreateAccessContext(
        Guid? departmentId,
        params string[] permissions)
    {
        return new AccessContext(
            Guid.NewGuid(),
            Guid.NewGuid(),
            departmentId,
            permissions);
    }

    private sealed class PpmpTestApp : IAsyncDisposable
    {
        private PpmpTestApp(
            PlanningDbContext db,
            FiscalYear fiscalYear,
            Guid ownDepartmentId,
            Guid otherDepartmentId,
            Guid inventoryItemId)
        {
            Db = db;
            FiscalYear = fiscalYear;
            OwnDepartmentId = ownDepartmentId;
            OtherDepartmentId = otherDepartmentId;
            InventoryItemId = inventoryItemId;
        }

        public PlanningDbContext Db { get; }

        public FiscalYear FiscalYear { get; }

        public Guid OwnDepartmentId { get; }

        public Guid OtherDepartmentId { get; }

        public Guid InventoryItemId { get; }

        public static async Task<PpmpTestApp> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<PlanningDbContext>()
                .UseInMemoryDatabase($"planning-visibility-{Guid.NewGuid():N}")
                .Options;

            var db = new PlanningDbContext(options);
            var fiscalYear = new FiscalYear(
                "FY-2026",
                "Fiscal Year 2026",
                new DateOnly(2026, 1, 1),
                new DateOnly(2026, 12, 31));

            db.FiscalYears.Add(fiscalYear);
            await db.SaveChangesAsync();

            return new PpmpTestApp(
                db,
                fiscalYear,
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid());
        }

        public PpmpService CreateService(
            AccessContext? accessContext,
            bool isAssignedApprover = false)
        {
            return new PpmpService(
                new PpmpRepository(Db),
                new FiscalYearRepository(Db),
                new FakeDepartmentLookup(
                    [OwnDepartmentId, OtherDepartmentId]),
                new FakeInventoryLookup(InventoryItemId),
                new FakeEmployeeLookup(),
                new FakeUsageProvider(),
                new FakePpmpApprovalAccessProvider(isAssignedApprover),
                new FakeAccessContextProvider(accessContext));
        }

        public async Task<Ppmp> SeedPpmpAsync(
            Guid departmentId,
            string code)
        {
            var ppmp = new Ppmp(
                FiscalYear.Id,
                departmentId,
                code,
                null);

            Db.Ppmps.Add(ppmp);
            await Db.SaveChangesAsync();

            return ppmp;
        }

        public async Task<Ppmp> SeedPpmpWithItemAsync(
            Guid departmentId,
            string code)
        {
            var ppmp = new Ppmp(
                FiscalYear.Id,
                departmentId,
                code,
                null);

            ppmp.AddItem(new PpmpItem(
                ppmp.Id,
                InventoryItemId,
                2m,
                10m));

            Db.Ppmps.Add(ppmp);
            await Db.SaveChangesAsync();

            return ppmp;
        }

        public ValueTask DisposeAsync()
        {
            return Db.DisposeAsync();
        }
    }

    private sealed class FakeDepartmentLookup(
        IReadOnlyCollection<Guid> departmentIds)
        : IPlanningDepartmentLookup
    {
        public Task<PlanningDepartmentInfo?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<PlanningDepartmentInfo?>(
                departmentIds.Contains(id)
                    ? new PlanningDepartmentInfo(
                        id,
                        "DEPT-01",
                        "Department",
                        true)
                    : null);
        }
    }

    private sealed class FakeInventoryLookup(Guid inventoryItemId)
        : IPlanningInventoryLookup
    {
        private readonly PlanningInventoryItemInfo _item = new(
            inventoryItemId,
            "ITEM-001",
            "Item 001",
            true,
            Guid.NewGuid(),
            "PCS",
            "Pieces",
            true);

        public Task<PlanningInventoryItemInfo?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<PlanningInventoryItemInfo?>(
                id == _item.Id ? _item : null);
        }

        public Task<IReadOnlyDictionary<Guid, PlanningInventoryItemInfo>>
            GetByIdsAsync(
                IReadOnlyCollection<Guid> inventoryItemIds,
                CancellationToken cancellationToken = default)
        {
            IReadOnlyDictionary<Guid, PlanningInventoryItemInfo> result =
                inventoryItemIds.Contains(_item.Id)
                    ? new Dictionary<Guid, PlanningInventoryItemInfo>
                    {
                        [_item.Id] = _item
                    }
                    : new Dictionary<Guid, PlanningInventoryItemInfo>();

            return Task.FromResult(result);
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
