using BuildingBlocks.Application.Security;
using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Inventory;

/// <summary>
/// Verifies that Inventory shared data is reachable for authorized users in
/// any department, that the cross-department read permission is not a
/// prerequisite, and that a missing access context fails closed.
/// </summary>
public class InventoryAccessContextTests
{
    [Fact]
    public async Task MissingAccessContext_DeniesReadsAndWrites()
    {
        // Arrange
        await using var app = await TestApp.CreateAsync();
        var denied = app.CreateService(null);

        // Reads
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.GetCategoriesAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.GetUnitsOfMeasureAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.GetItemsAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.GetStockBalanceSummariesAsync(null, null));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.GetStockByBarcodeAsync(app.Item.StockNumber));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.GetStockCardAsync(app.Item.Id, null));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.GetWarehousesAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.GetStorageLocationsAsync(null));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.GetLocationStockBalancesByItemIdAsync(app.Item.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.GetInventoryLocationStockSummaryAsync(app.Item.Id));

        // Writes
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.CreateWarehouseAsync(
                new CreateWarehouseRequest("WH-DENIED", "Denied")));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    app.WarehouseId,
                    "LOC-DENIED",
                    "Denied")));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.UpdateItemAsync(
                app.Item.Id,
                new UpdateInventoryItemRequest(
                    "Changed",
                    app.Item.CategoryId,
                    app.Item.UnitOfMeasureId,
                    null,
                    0m)));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.ReceiveStockAtLocationAsync(
                new ReceiveStockAtLocationRequest(
                    app.Item.Id,
                    app.LocationA.Id,
                    1m,
                    "DENIED-RECEIVE")));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.IssueStockAtLocationAsync(
                new IssueStockAtLocationRequest(
                    app.Item.Id,
                    app.LocationA.Id,
                    1m,
                    "DENIED-ISSUE")));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.TransferStockBetweenLocationsAsync(
                new TransferStockRequest(
                    app.Item.Id,
                    app.LocationA.Id,
                    app.LocationB.Id,
                    1m,
                    "DENIED-TRANSFER")));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.AdjustStockAtLocationAsync(
                new AdjustStockAtLocationRequest(
                    app.Item.Id,
                    app.LocationA.Id,
                    1m,
                    "Denied adjustment")));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => denied.DeactivateItemAsync(app.Item.Id));

        // No denied write changed the shared stock.
        var balance = await app.Service.GetLocationStockBalanceAsync(
            app.Item.Id,
            app.LocationA.Id);

        Assert.NotNull(balance);
        Assert.Equal(10m, balance.QuantityOnHand);
        Assert.Null(
            await app.Service.GetLocationStockBalanceAsync(
                app.Item.Id,
                app.LocationB.Id));
    }

    [Fact]
    public async Task SharedStock_IsVisibleWithoutGlobalReadOrMatchingDepartment()
    {
        // Arrange
        await using var app = await TestApp.CreateAsync();

        // A user from another department without data.global.read.
        var service = app.CreateService(
            InventoryAccessTestData.CreateContext(
                Guid.NewGuid(),
                "inventory.stock.read"));

        // Act
        var items = await service.GetItemsAsync();
        var summaries = await service.GetStockBalanceSummariesAsync(null, null);
        var stockCard = await service.GetStockCardAsync(app.Item.Id, null);
        var locationBalances =
            await service.GetLocationStockBalancesByItemIdAsync(app.Item.Id);

        // Assert: no department filter hides the shared records.
        Assert.Contains(items, item => item.Id == app.Item.Id);

        var summary = Assert.Single(
            summaries,
            entry => entry.InventoryItemId == app.Item.Id);

        Assert.Equal(10m, summary.QuantityOnHand);
        Assert.NotEmpty(stockCard.Items);

        var locationBalance = Assert.Single(locationBalances);
        Assert.Equal(app.LocationA.Id, locationBalance.StorageLocationId);
        Assert.Equal(10m, locationBalance.QuantityOnHand);
    }

    [Fact]
    public async Task AuthorizedPersonnel_CanOperateSharedStockAcrossDepartments()
    {
        // Arrange
        await using var app = await TestApp.CreateAsync();

        var service = app.CreateService(
            InventoryAccessTestData.CreateContext(
                Guid.NewGuid(),
                "inventory.stock.read",
                "inventory.stock.receive",
                "inventory.stock.issue",
                "inventory.stock.adjust"));

        // Act: receive, transfer, adjust, and issue on the shared warehouse.
        await service.ReceiveStockAtLocationAsync(
            new ReceiveStockAtLocationRequest(
                app.Item.Id,
                app.LocationB.Id,
                4m,
                "RECEIVE-B"));

        await service.TransferStockBetweenLocationsAsync(
            new TransferStockRequest(
                app.Item.Id,
                app.LocationA.Id,
                app.LocationB.Id,
                2m,
                "TRANSFER-1"));

        await service.AdjustStockAtLocationAsync(
            new AdjustStockAtLocationRequest(
                app.Item.Id,
                app.LocationB.Id,
                5m,
                "Physical count"));

        await service.IssueStockAtLocationAsync(
            new IssueStockAtLocationRequest(
                app.Item.Id,
                app.LocationB.Id,
                1m,
                "ISSUE-1"));

        // Assert
        var locationA = await service.GetLocationStockBalanceAsync(
            app.Item.Id,
            app.LocationA.Id);
        var locationB = await service.GetLocationStockBalanceAsync(
            app.Item.Id,
            app.LocationB.Id);
        var aggregate = await service.GetStockBalanceAsync(app.Item.Id);

        Assert.Equal(8m, locationA!.QuantityOnHand);
        Assert.Equal(4m, locationB!.QuantityOnHand);
        Assert.Equal(12m, aggregate!.QuantityOnHand);
    }

    private sealed class TestApp : IAsyncDisposable
    {
        private TestApp(
            InventoryDbContext db,
            InventoryService service,
            Guid warehouseId,
            InventoryItem item,
            StorageLocation locationA,
            StorageLocation locationB)
        {
            Db = db;
            Service = service;
            WarehouseId = warehouseId;
            Item = item;
            LocationA = locationA;
            LocationB = locationB;
        }

        public InventoryDbContext Db { get; }

        public InventoryService Service { get; }

        public Guid WarehouseId { get; }

        public InventoryItem Item { get; }

        public StorageLocation LocationA { get; }

        public StorageLocation LocationB { get; }

        public InventoryService CreateService(AccessContext? accessContext)
        {
            return new InventoryService(
                new InventoryRepository(Db),
                new FakeItemUsageLookup(),
                new TestAccessContextProvider(accessContext));
        }

        public static async Task<TestApp> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<InventoryDbContext>()
                .UseInMemoryDatabase($"inventory-access-{Guid.NewGuid():N}")
                .Options;

            var db = new InventoryDbContext(options);

            var service = new InventoryService(
                new InventoryRepository(db),
                new FakeItemUsageLookup(),
                InventoryAccessTestData.Provider());

            var warehouse = await service.CreateWarehouseAsync(
                new CreateWarehouseRequest("WH-001", "Main Warehouse"));

            var category = new InventoryCategory("CAT-001", "Category");
            var unit = new UnitOfMeasure("PCS", "Pieces");
            db.InventoryCategories.Add(category);
            db.UnitsOfMeasure.Add(unit);
            await db.SaveChangesAsync();

            var item = await service.CreateItemAsync(
                new CreateInventoryItemRequest(
                    "ITEM-001",
                    "Item",
                    category.Id,
                    unit.Id,
                    null,
                    0m));

            var locationA = await service.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    warehouse.Id,
                    "LOC-A",
                    "Location A"));

            var locationB = await service.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    warehouse.Id,
                    "LOC-B",
                    "Location B"));

            await service.ReceiveStockAtLocationAsync(
                new ReceiveStockAtLocationRequest(
                    item.Id,
                    locationA.Id,
                    10m,
                    "OPEN-A"));

            return new TestApp(
                db,
                service,
                warehouse.Id,
                item,
                locationA,
                locationB);
        }

        public ValueTask DisposeAsync()
        {
            return Db.DisposeAsync();
        }
    }

    private sealed class TestAccessContextProvider(
        AccessContext? accessContext) : IAccessContextProvider
    {
        public Task<AccessContext?> GetAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(accessContext);
        }
    }

    private sealed class FakeItemUsageLookup : IInventoryItemUsageLookup
    {
        public Task<bool> IsItemOnOpenRequisitionAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task<bool> IsItemReferencedByHistoryAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }
    }
}
