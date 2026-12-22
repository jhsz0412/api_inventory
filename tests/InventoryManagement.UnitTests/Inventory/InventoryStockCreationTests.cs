using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Inventory;

public class InventoryStockCreationTests
{
    [Fact]
    public async Task CreateStockAsync_ValidRequest_CreatesBalancesTransactionAndStatus()
    {
        // Arrange
        await using var app = await StockCreationTestApp.CreateAsync();

        // Act
        var summary = await app.Service.CreateStockAsync(
            new CreateStockRequest(
                app.Item.Id,
                app.LocationA.Id,
                50m,
                20m,
                "Initial count"));

        // Assert
        Assert.Equal(app.Item.Id, summary.InventoryItemId);
        Assert.Equal("ITEM-001", summary.ItemCode);
        Assert.Equal(app.Item.StockNumber, summary.StockNumber);
        Assert.Equal("Item", summary.ItemName);
        Assert.Equal(50m, summary.QuantityOnHand);
        Assert.Equal(20m, summary.ReorderLevel);
        Assert.Equal(InventoryStockStatuses.InStock, summary.Status);
        Assert.True(summary.IsActive);
        Assert.NotNull(summary.LastUpdatedUtc);

        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.NotNull(locationBalance);
        Assert.NotNull(aggregateBalance);
        Assert.Equal(50m, locationBalance.QuantityOnHand);
        Assert.Equal(50m, aggregateBalance.QuantityOnHand);

        var item = await app.Service.GetItemByIdAsync(app.Item.Id);
        Assert.NotNull(item);
        Assert.Equal(20m, item.ReorderLevel);

        var transaction = Assert.Single(
            await app.Service.GetStockTransactionsAsync(app.Item.Id));

        Assert.Equal(
            InventoryStockTransactionType.StockIn,
            transaction.TransactionType);
        Assert.Equal(50m, transaction.Quantity);
        Assert.Equal(0m, transaction.QuantityBefore);
        Assert.Equal(50m, transaction.QuantityAfter);
        Assert.Equal(app.LocationA.Id, transaction.StorageLocationId);
        Assert.Equal("Initial count", transaction.Remarks);
        Assert.StartsWith(
            $"OPENING-{app.Item.StockNumber}-",
            transaction.ReferenceNumber);
    }

    [Fact]
    public async Task CreateStockAsync_WithoutRemarks_UsesDefaultRemarks()
    {
        // Arrange
        await using var app = await StockCreationTestApp.CreateAsync();

        // Act
        await app.Service.CreateStockAsync(
            new CreateStockRequest(
                app.Item.Id,
                app.LocationA.Id,
                5m,
                0m));

        // Assert
        var transaction = Assert.Single(
            await app.Service.GetStockTransactionsAsync(app.Item.Id));

        Assert.Equal("Opening stock entry", transaction.Remarks);
    }

    [Fact]
    public async Task CreateStockAsync_QuantityAtOrBelowReorderLevel_IsLowStock()
    {
        // Arrange
        await using var app = await StockCreationTestApp.CreateAsync();

        // Act
        var summary = await app.Service.CreateStockAsync(
            new CreateStockRequest(
                app.Item.Id,
                app.LocationA.Id,
                10m,
                10m));

        // Assert
        Assert.Equal(InventoryStockStatuses.LowStock, summary.Status);
    }

    [Fact]
    public async Task CreateStockAsync_ItemAlreadyHasStock_IsRejected()
    {
        // Arrange
        await using var app = await StockCreationTestApp.CreateAsync();
        await app.Service.CreateStockAsync(
            new CreateStockRequest(
                app.Item.Id,
                app.LocationA.Id,
                5m,
                0m));

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateStockAsync(
                new CreateStockRequest(
                    app.Item.Id,
                    app.LocationB.Id,
                    3m,
                    0m)));

        Assert.Contains("already has stock on hand", exception.Message);

        var locationB = await app.GetLocationBalanceAsync(app.LocationB.Id);
        Assert.Null(locationB);

        var transaction = Assert.Single(
            await app.Service.GetStockTransactionsAsync(app.Item.Id));
        Assert.Equal(5m, transaction.Quantity);
    }

    [Fact]
    public async Task CreateStockAsync_InactiveItem_IsRejected()
    {
        // Arrange
        await using var app = await StockCreationTestApp.CreateAsync();
        app.Item.Deactivate();
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateStockAsync(
                new CreateStockRequest(
                    app.Item.Id,
                    app.LocationA.Id,
                    5m,
                    0m)));

        Assert.Contains("inactive", exception.Message);
        Assert.Null(await app.GetAggregateBalanceAsync());
    }

    [Fact]
    public async Task CreateStockAsync_InactiveLocation_IsRejected()
    {
        // Arrange
        await using var app = await StockCreationTestApp.CreateAsync();
        app.LocationA.Deactivate();
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateStockAsync(
                new CreateStockRequest(
                    app.Item.Id,
                    app.LocationA.Id,
                    5m,
                    0m)));

        Assert.Contains("inactive storage location", exception.Message);
        Assert.Null(await app.GetAggregateBalanceAsync());
    }

    [Fact]
    public async Task CreateStockAsync_NonPositiveQuantity_IsRejected()
    {
        // Arrange
        await using var app = await StockCreationTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.CreateStockAsync(
                new CreateStockRequest(
                    app.Item.Id,
                    app.LocationA.Id,
                    0m,
                    0m)));
    }

    [Fact]
    public async Task CreateStockAsync_NegativeReorderLevel_IsRejected()
    {
        // Arrange
        await using var app = await StockCreationTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.CreateStockAsync(
                new CreateStockRequest(
                    app.Item.Id,
                    app.LocationA.Id,
                    5m,
                    -1m)));
    }

    [Fact]
    public async Task CreateStockAsync_UnknownItem_IsRejected()
    {
        // Arrange
        await using var app = await StockCreationTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => app.Service.CreateStockAsync(
                new CreateStockRequest(
                    Guid.NewGuid(),
                    app.LocationA.Id,
                    5m,
                    0m)));
    }

    [Fact]
    public async Task CreateStockAsync_UnknownLocation_IsRejected()
    {
        // Arrange
        await using var app = await StockCreationTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => app.Service.CreateStockAsync(
                new CreateStockRequest(
                    app.Item.Id,
                    Guid.NewGuid(),
                    5m,
                    0m)));
    }

    [Fact]
    public async Task CreateStockAsync_InconsistentBalances_IsRejected()
    {
        // Arrange
        await using var app = await StockCreationTestApp.CreateAsync();
        await app.Service.CreateStockAsync(
            new CreateStockRequest(
                app.Item.Id,
                app.LocationA.Id,
                5m,
                0m));

        var aggregateBalance = await app.GetAggregateBalanceAsync();
        aggregateBalance!.DecreaseStock(3m);
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateStockAsync(
                new CreateStockRequest(
                    app.Item.Id,
                    app.LocationB.Id,
                    5m,
                    0m)));

        Assert.Contains("inconsistent stock balances", exception.Message);
        Assert.Null(await app.GetLocationBalanceAsync(app.LocationB.Id));
    }

    private sealed class StockCreationTestApp : IAsyncDisposable
    {
        private StockCreationTestApp(
            InventoryDbContext db,
            InventoryService service,
            InventoryItem item,
            StorageLocation locationA,
            StorageLocation locationB)
        {
            Db = db;
            Service = service;
            Item = item;
            LocationA = locationA;
            LocationB = locationB;
        }

        public InventoryDbContext Db { get; }

        public InventoryService Service { get; }

        public InventoryItem Item { get; }

        public StorageLocation LocationA { get; }

        public StorageLocation LocationB { get; }

        public static async Task<StockCreationTestApp> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<InventoryDbContext>()
                .UseInMemoryDatabase($"inventory-{Guid.NewGuid():N}")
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
                    10m));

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

            return new StockCreationTestApp(
                db,
                service,
                item,
                locationA,
                locationB);
        }

        public Task<InventoryStockBalance?> GetAggregateBalanceAsync()
        {
            return Service.GetStockBalanceAsync(Item.Id);
        }

        public Task<InventoryLocationStockBalance?> GetLocationBalanceAsync(
            Guid storageLocationId)
        {
            return Service.GetLocationStockBalanceAsync(
                Item.Id,
                storageLocationId);
        }

        public ValueTask DisposeAsync()
        {
            return Db.DisposeAsync();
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
