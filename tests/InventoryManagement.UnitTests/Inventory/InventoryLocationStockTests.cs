using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Inventory;

public class InventoryLocationStockTests
{
    [Fact]
    public async Task ReceiveStockAtLocationAsync_ValidQuantity_IncreasesBothBalances()
    {
        // Arrange
        await using var app = await LocationStockTestApp.CreateAsync();

        // Act
        await app.ReceiveAsync(app.LocationA.Id, 5m, "OPEN-A");

        // Assert
        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.NotNull(locationBalance);
        Assert.NotNull(aggregateBalance);
        Assert.Equal(5m, locationBalance.QuantityOnHand);
        Assert.Equal(5m, aggregateBalance.QuantityOnHand);

        var transaction = Assert.Single(
            await app.Service.GetStockTransactionsAsync(app.Item.Id));

        Assert.Equal(
            InventoryStockTransactionType.StockIn,
            transaction.TransactionType);
        Assert.Equal(5m, transaction.Quantity);
        Assert.Equal(0m, transaction.QuantityBefore);
        Assert.Equal(5m, transaction.QuantityAfter);
        Assert.Equal(app.LocationA.Id, transaction.StorageLocationId);
    }

    [Fact]
    public async Task IssueStockAtLocationAsync_WithSufficientStock_DecreasesBothBalances()
    {
        // Arrange
        await using var app = await LocationStockTestApp.CreateAsync();
        await app.ReceiveAsync(app.LocationA.Id, 5m, "OPEN-A");

        // Act
        await app.IssueAsync(app.LocationA.Id, 2m, "ISSUE-A");

        // Assert
        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.NotNull(locationBalance);
        Assert.NotNull(aggregateBalance);
        Assert.Equal(3m, locationBalance.QuantityOnHand);
        Assert.Equal(3m, aggregateBalance.QuantityOnHand);

        var transaction = Assert.Single(
            await app.Service.GetStockTransactionsAsync(app.Item.Id),
            x => x.TransactionType == InventoryStockTransactionType.StockOut);

        Assert.Equal(2m, transaction.Quantity);
        Assert.Equal(5m, transaction.QuantityBefore);
        Assert.Equal(3m, transaction.QuantityAfter);
        Assert.Equal(app.LocationA.Id, transaction.StorageLocationId);
    }

    [Fact]
    public async Task IssueStockAtLocationAsync_ExceedingLocationStock_IsRejected()
    {
        // Arrange
        await using var app = await LocationStockTestApp.CreateAsync();
        await app.ReceiveAsync(app.LocationA.Id, 3m, "OPEN-A");
        await app.ReceiveAsync(app.LocationB.Id, 10m, "OPEN-B");

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.IssueAsync(app.LocationA.Id, 4m, "ISSUE-A"));

        Assert.Contains("Insufficient stock at this location", exception.Message);

        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(3m, locationBalance!.QuantityOnHand);
        Assert.Equal(13m, aggregateBalance!.QuantityOnHand);
    }

    [Fact]
    public async Task IssueStockAtLocationAsync_InconsistentAggregateAndLocationBalances_IsRejected()
    {
        // Arrange
        await using var app = await LocationStockTestApp.CreateAsync();
        await app.ReceiveAsync(app.LocationA.Id, 5m, "OPEN-A");

        // Simulate legacy data where the aggregate balance no longer equals
        // the sum of the location balances.
        var aggregateBalance = await app.GetAggregateBalanceAsync();
        aggregateBalance!.DecreaseStock(3m);
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.IssueAsync(app.LocationA.Id, 4m, "ISSUE-A"));

        Assert.Contains("inconsistent stock balances", exception.Message);

        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);

        Assert.Equal(5m, locationBalance!.QuantityOnHand);
        Assert.Equal(2m, aggregateBalance.QuantityOnHand);
    }

    [Fact]
    public async Task ReceiveStockAtLocationAsync_InconsistentAggregateAndLocationBalances_IsRejected()
    {
        // Arrange
        await using var app = await LocationStockTestApp.CreateAsync();
        await app.ReceiveAsync(app.LocationA.Id, 5m, "OPEN-A");

        // Simulate legacy data where the aggregate balance no longer equals
        // the sum of the location balances.
        var aggregateBalance = await app.GetAggregateBalanceAsync();
        aggregateBalance!.DecreaseStock(3m);
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.ReceiveAsync(app.LocationA.Id, 4m, "RECEIVE-B"));

        Assert.Contains("inconsistent stock balances", exception.Message);

        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);

        Assert.Equal(5m, locationBalance!.QuantityOnHand);
        Assert.Equal(2m, aggregateBalance.QuantityOnHand);

        // The receipt wrote no stock transaction.
        var transaction = Assert.Single(
            await app.Service.GetStockTransactionsAsync(app.Item.Id));

        Assert.Equal("OPEN-A", transaction.ReferenceNumber);
    }

    [Fact]
    public async Task ReceiveStockAtLocationAsync_InactiveLocation_IsRejected()
    {
        // Arrange
        await using var app = await LocationStockTestApp.CreateAsync();
        app.LocationA.Deactivate();
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.ReceiveAsync(app.LocationA.Id, 5m, "OPEN-A"));

        Assert.Contains("inactive", exception.Message);

        Assert.Null(await app.GetLocationBalanceAsync(app.LocationA.Id));
        Assert.Null(await app.GetAggregateBalanceAsync());
    }

    [Fact]
    public async Task IssueStockAtLocationAsync_InactiveLocation_IsRejected()
    {
        // Arrange
        await using var app = await LocationStockTestApp.CreateAsync();
        await app.ReceiveAsync(app.LocationA.Id, 5m, "OPEN-A");

        app.LocationA.Deactivate();
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.IssueAsync(app.LocationA.Id, 1m, "ISSUE-A"));

        Assert.Contains("inactive", exception.Message);

        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(5m, locationBalance!.QuantityOnHand);
        Assert.Equal(5m, aggregateBalance!.QuantityOnHand);
    }

    [Fact]
    public async Task AdjustStockAtLocationAsync_InactiveLocation_IsRejected()
    {
        // Arrange
        await using var app = await LocationStockTestApp.CreateAsync();
        await app.ReceiveAsync(app.LocationA.Id, 5m, "OPEN-A");

        app.LocationA.Deactivate();
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.AdjustStockAtLocationAsync(
                new AdjustStockAtLocationRequest(
                    app.Item.Id,
                    app.LocationA.Id,
                    8m,
                    "Physical count adjustment")));

        Assert.Contains("inactive", exception.Message);

        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(5m, locationBalance!.QuantityOnHand);
        Assert.Equal(5m, aggregateBalance!.QuantityOnHand);
    }

    [Fact]
    public async Task ReceiveStockAtLocationAsync_DuplicateReference_DoesNotReceiveTwice()
    {
        // Arrange
        await using var app = await LocationStockTestApp.CreateAsync();
        await app.ReceiveAsync(app.LocationA.Id, 5m, "OPEN-A");

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.ReceiveAsync(app.LocationA.Id, 5m, "OPEN-A"));

        Assert.Contains("already been processed", exception.Message);

        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(5m, locationBalance!.QuantityOnHand);
        Assert.Equal(5m, aggregateBalance!.QuantityOnHand);

        var transactions =
            await app.Service.GetStockTransactionsAsync(app.Item.Id);

        Assert.Single(transactions);
    }

    [Fact]
    public async Task IssueStockAtLocationBatchAsync_RepeatedReference_DoesNotDeductTwice()
    {
        // Arrange
        await using var app = await LocationStockTestApp.CreateAsync();
        await app.ReceiveAsync(app.LocationA.Id, 5m, "OPEN-A");

        var request = new IssueStockAtLocationBatchRequest(
            "ISSUE-BATCH",
            [
                new IssueStockAtLocationBatchItemRequest(
                    app.Item.Id,
                    app.LocationA.Id,
                    2m)
            ]);

        // Act: replaying the same reference must be idempotent.
        await app.Service.IssueStockAtLocationBatchAsync(request);
        await app.Service.IssueStockAtLocationBatchAsync(request);

        // Assert
        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(3m, locationBalance!.QuantityOnHand);
        Assert.Equal(3m, aggregateBalance!.QuantityOnHand);

        var transactions =
            await app.Service.GetStockTransactionsAsync(app.Item.Id);

        Assert.Single(
            transactions,
            x => x.TransactionType == InventoryStockTransactionType.StockOut);
    }

    [Fact]
    public async Task IssueStockAtLocationBatchAsync_WithSufficientStock_DecreasesBothBalances()
    {
        // Arrange
        await using var app = await LocationStockTestApp.CreateAsync();
        await app.ReceiveAsync(app.LocationA.Id, 3m, "OPEN-A");
        await app.ReceiveAsync(
            app.LocationB.Id,
            4m,
            "OPEN-B",
            app.OtherItem.Id);

        // Act
        await app.Service.IssueStockAtLocationBatchAsync(
            new IssueStockAtLocationBatchRequest(
                "ISSUE-BATCH",
                [
                    new IssueStockAtLocationBatchItemRequest(
                        app.Item.Id,
                        app.LocationA.Id,
                        2m),
                    new IssueStockAtLocationBatchItemRequest(
                        app.OtherItem.Id,
                        app.LocationB.Id,
                        3m)
                ]));

        // Assert
        var locationA = await app.GetLocationBalanceAsync(app.LocationA.Id);
        var locationB = await app.GetLocationBalanceAsync(
            app.LocationB.Id,
            app.OtherItem.Id);
        var aggregateBalance = await app.GetAggregateBalanceAsync();
        var otherAggregateBalance = await app.GetAggregateBalanceAsync(
            app.OtherItem.Id);

        Assert.Equal(1m, locationA!.QuantityOnHand);
        Assert.Equal(1m, locationB!.QuantityOnHand);
        Assert.Equal(1m, aggregateBalance!.QuantityOnHand);
        Assert.Equal(1m, otherAggregateBalance!.QuantityOnHand);
    }

    [Fact]
    public async Task TransferStockBetweenLocationsAsync_LeavesAggregateUnchanged()
    {
        // Arrange
        await using var app = await LocationStockTestApp.CreateAsync();
        await app.ReceiveAsync(app.LocationA.Id, 5m, "OPEN-A");

        // Act
        await app.Service.TransferStockBetweenLocationsAsync(
            new TransferStockRequest(
                app.Item.Id,
                app.LocationA.Id,
                app.LocationB.Id,
                2m,
                "TRANSFER-1"));

        // Assert
        var locationA = await app.GetLocationBalanceAsync(app.LocationA.Id);
        var locationB = await app.GetLocationBalanceAsync(app.LocationB.Id);
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(3m, locationA!.QuantityOnHand);
        Assert.Equal(2m, locationB!.QuantityOnHand);
        Assert.Equal(5m, aggregateBalance!.QuantityOnHand);
    }

    [Fact]
    public async Task AdjustStockAtLocationAsync_UpdatesBothBalances()
    {
        // Arrange
        await using var app = await LocationStockTestApp.CreateAsync();
        await app.ReceiveAsync(app.LocationA.Id, 5m, "OPEN-A");

        // Act
        await app.Service.AdjustStockAtLocationAsync(
            new AdjustStockAtLocationRequest(
                app.Item.Id,
                app.LocationA.Id,
                8m,
                "Physical count adjustment"));

        // Assert
        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);
        var aggregateBalance = await app.GetAggregateBalanceAsync();

        Assert.Equal(8m, locationBalance!.QuantityOnHand);
        Assert.Equal(8m, aggregateBalance!.QuantityOnHand);

        var adjustment = Assert.Single(
            await app.Service.GetStockTransactionsAsync(app.Item.Id),
            x => x.TransactionType == InventoryStockTransactionType.Adjustment);

        Assert.Equal(3m, adjustment.Quantity);
        Assert.Equal(5m, adjustment.QuantityBefore);
        Assert.Equal(8m, adjustment.QuantityAfter);
        Assert.Equal(app.LocationA.Id, adjustment.StorageLocationId);
    }

    [Fact]
    public async Task AdjustStockAtLocationAsync_InconsistentAggregateAndLocationBalances_IsRejected()
    {
        // Arrange
        await using var app = await LocationStockTestApp.CreateAsync();
        await app.ReceiveAsync(app.LocationA.Id, 5m, "OPEN-A");

        var aggregateBalance = await app.GetAggregateBalanceAsync();
        aggregateBalance!.DecreaseStock(3m);
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.AdjustStockAtLocationAsync(
                new AdjustStockAtLocationRequest(
                    app.Item.Id,
                    app.LocationA.Id,
                    1m,
                    "Invalid adjustment")));

        Assert.Contains("inconsistent stock balances", exception.Message);

        var locationBalance = await app.GetLocationBalanceAsync(
            app.LocationA.Id);

        Assert.Equal(5m, locationBalance!.QuantityOnHand);
        Assert.Equal(2m, aggregateBalance.QuantityOnHand);

        // The adjustment wrote no stock transaction.
        var transaction = Assert.Single(
            await app.Service.GetStockTransactionsAsync(app.Item.Id));

        Assert.Equal(InventoryStockTransactionType.StockIn, transaction.TransactionType);
    }

    private sealed class LocationStockTestApp : IAsyncDisposable
    {
        private LocationStockTestApp(
            InventoryDbContext db,
            InventoryService service,
            InventoryItem item,
            InventoryItem otherItem,
            StorageLocation locationA,
            StorageLocation locationB)
        {
            Db = db;
            Service = service;
            Item = item;
            OtherItem = otherItem;
            LocationA = locationA;
            LocationB = locationB;
        }

        public InventoryDbContext Db { get; }

        public InventoryService Service { get; }

        public InventoryItem Item { get; }

        public InventoryItem OtherItem { get; }

        public StorageLocation LocationA { get; }

        public StorageLocation LocationB { get; }

        public static async Task<LocationStockTestApp> CreateAsync()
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
                    0m));

            var otherItem = await service.CreateItemAsync(
                new CreateInventoryItemRequest(
                    "ITEM-002",
                    "Other Item",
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

            return new LocationStockTestApp(
                db,
                service,
                item,
                otherItem,
                locationA,
                locationB);
        }

        public Task<InventoryStockBalance?> GetAggregateBalanceAsync(
            Guid? inventoryItemId = null)
        {
            return Service.GetStockBalanceAsync(
                inventoryItemId ?? Item.Id);
        }

        public Task<InventoryLocationStockBalance?> GetLocationBalanceAsync(
            Guid storageLocationId,
            Guid? inventoryItemId = null)
        {
            return Service.GetLocationStockBalanceAsync(
                inventoryItemId ?? Item.Id,
                storageLocationId);
        }

        public Task ReceiveAsync(
            Guid storageLocationId,
            decimal quantity,
            string referenceNumber,
            Guid? inventoryItemId = null)
        {
            return Service.ReceiveStockAtLocationAsync(
                new ReceiveStockAtLocationRequest(
                    inventoryItemId ?? Item.Id,
                    storageLocationId,
                    quantity,
                    referenceNumber));
        }

        public Task IssueAsync(
            Guid storageLocationId,
            decimal quantity,
            string referenceNumber)
        {
            return Service.IssueStockAtLocationAsync(
                new IssueStockAtLocationRequest(
                    Item.Id,
                    storageLocationId,
                    quantity,
                    referenceNumber));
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
