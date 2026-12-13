using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Inventory;

public class StorageLocationCrudTests
{
    [Fact]
    public async Task CreateStorageLocationAsync_ValidRequest_NormalizesCodeAndTrimsFields()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();

        // Act
        var location = await app.Service.CreateStorageLocationAsync(
            new CreateStorageLocationRequest(
                app.Warehouse.Id,
                "  loc-a  ",
                "  Aisle A  ",
                "  Main aisle  "));

        // Assert
        Assert.Equal("LOC-A", location.Code);
        Assert.Equal("Aisle A", location.Name);
        Assert.Equal("Main aisle", location.Description);
        Assert.Equal(app.Warehouse.Id, location.WarehouseId);
        Assert.True(location.IsActive);
    }

    [Fact]
    public async Task CreateStorageLocationAsync_EmptyWarehouseId_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    Guid.Empty,
                    "LOC-A",
                    "Aisle A")));
    }

    [Fact]
    public async Task CreateStorageLocationAsync_UnknownWarehouse_ThrowsKeyNotFoundException()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => app.Service.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    Guid.NewGuid(),
                    "LOC-A",
                    "Aisle A")));
    }

    [Fact]
    public async Task CreateStorageLocationAsync_InactiveWarehouse_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        await app.Service.SetWarehouseActiveStatusAsync(
            app.Warehouse.Id, false);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.CreateLocationAsync(app.Warehouse.Id, "LOC-A"));

        Assert.Contains("inactive warehouse", exception.Message);
    }

    [Fact]
    public async Task CreateStorageLocationAsync_DuplicateCodeInSameWarehouse_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        await app.CreateLocationAsync(app.Warehouse.Id, "LOC-A");

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.CreateLocationAsync(app.Warehouse.Id, "loc-a"));

        Assert.Contains("already exists", exception.Message);
    }

    [Fact]
    public async Task CreateStorageLocationAsync_SameCodeInDifferentWarehouse_IsAllowed()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        await app.CreateLocationAsync(app.Warehouse.Id, "LOC-A");

        // Act
        var other = await app.CreateLocationAsync(
            app.OtherWarehouse.Id, "LOC-A");

        // Assert
        Assert.Equal("LOC-A", other.Code);
        Assert.Equal(app.OtherWarehouse.Id, other.WarehouseId);
    }

    [Fact]
    public async Task CreateStorageLocationAsync_EmptyName_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    app.Warehouse.Id,
                    "LOC-A",
                    "   ")));
    }

    [Fact]
    public async Task CreateStorageLocationAsync_CodeExceedingMaximumLength_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        var code = new string('L', 31);

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.CreateLocationAsync(app.Warehouse.Id, code));
    }

    [Fact]
    public async Task GetStorageLocationsAsync_WithoutFilter_ReturnsAllLocations()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        await app.CreateLocationAsync(app.Warehouse.Id, "LOC-A");
        await app.CreateLocationAsync(app.OtherWarehouse.Id, "LOC-B");

        // Act
        var locations = await app.Service.GetStorageLocationsAsync(null);

        // Assert
        Assert.Equal(2, locations.Count);
    }

    [Fact]
    public async Task GetStorageLocationsAsync_WithWarehouseFilter_ReturnsOnlyThatWarehouse()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        await app.CreateLocationAsync(app.Warehouse.Id, "LOC-A");
        await app.CreateLocationAsync(app.OtherWarehouse.Id, "LOC-B");

        // Act
        var locations = await app.Service.GetStorageLocationsAsync(
            app.Warehouse.Id);

        // Assert
        var location = Assert.Single(locations);
        Assert.Equal(app.Warehouse.Id, location.WarehouseId);
    }

    [Fact]
    public async Task GetStorageLocationsAsync_UnknownWarehouseFilter_ThrowsKeyNotFoundException()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => app.Service.GetStorageLocationsAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetStorageLocationsAsync_EmptyWarehouseFilter_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.GetStorageLocationsAsync(Guid.Empty));
    }

    [Fact]
    public async Task GetStorageLocationByIdAsync_ReturnsPersistedLocation()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        var location = await app.CreateLocationAsync(
            app.Warehouse.Id, "LOC-A");

        // Act
        var fetched = await app.Service.GetStorageLocationByIdAsync(
            location.Id);

        // Assert
        Assert.NotNull(fetched);
        Assert.Equal(location.Id, fetched.Id);
    }

    [Fact]
    public async Task GetStorageLocationByIdAsync_EmptyId_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.GetStorageLocationByIdAsync(Guid.Empty));
    }

    [Fact]
    public async Task UpdateStorageLocationAsync_ChangesDetailsAndPreservesCodeAndWarehouse()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        var location = await app.CreateLocationAsync(
            app.Warehouse.Id, "LOC-A");

        // Act
        var updated = await app.Service.UpdateStorageLocationAsync(
            location.Id,
            new UpdateStorageLocationRequest(
                "  Renamed Aisle  ",
                "  Updated description  "));

        // Assert
        Assert.NotNull(updated);
        Assert.Equal("LOC-A", updated.Code);
        Assert.Equal(app.Warehouse.Id, updated.WarehouseId);
        Assert.Equal("Renamed Aisle", updated.Name);
        Assert.Equal("Updated description", updated.Description);
    }

    [Fact]
    public async Task UpdateStorageLocationAsync_EmptyName_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        var location = await app.CreateLocationAsync(
            app.Warehouse.Id, "LOC-A");

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.UpdateStorageLocationAsync(
                location.Id,
                new UpdateStorageLocationRequest("   ")));
    }

    [Fact]
    public async Task UpdateStorageLocationAsync_UnknownLocation_ReturnsNull()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();

        // Act
        var updated = await app.Service.UpdateStorageLocationAsync(
            Guid.NewGuid(),
            new UpdateStorageLocationRequest("Renamed"));

        // Assert
        Assert.Null(updated);
    }

    [Fact]
    public async Task SetStorageLocationActiveStatusAsync_TogglesActiveState()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        var location = await app.CreateLocationAsync(
            app.Warehouse.Id, "LOC-A");

        // Act
        var deactivated =
            await app.Service.SetStorageLocationActiveStatusAsync(
                location.Id, false);

        // Assert
        Assert.NotNull(deactivated);
        Assert.False(deactivated.IsActive);

        // Act
        var reactivated =
            await app.Service.SetStorageLocationActiveStatusAsync(
                location.Id, true);

        // Assert
        Assert.NotNull(reactivated);
        Assert.True(reactivated.IsActive);
    }

    [Fact]
    public async Task SetStorageLocationActiveStatusAsync_InactiveWarehouse_BlocksActivation()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        var location = await app.CreateLocationAsync(
            app.Warehouse.Id, "LOC-A");
        await app.Service.SetStorageLocationActiveStatusAsync(
            location.Id, false);
        await app.Service.SetWarehouseActiveStatusAsync(
            app.Warehouse.Id, false);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.SetStorageLocationActiveStatusAsync(
                location.Id, true));

        Assert.Contains("inactive", exception.Message);
    }

    [Fact]
    public async Task SetStorageLocationActiveStatusAsync_InactiveWarehouseAllowsDeactivation()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        var location = await app.CreateLocationAsync(
            app.Warehouse.Id, "LOC-A");
        await app.Service.SetWarehouseActiveStatusAsync(
            app.Warehouse.Id, false);

        // Act
        var deactivated =
            await app.Service.SetStorageLocationActiveStatusAsync(
                location.Id, false);

        // Assert
        Assert.NotNull(deactivated);
        Assert.False(deactivated.IsActive);
    }

    [Fact]
    public async Task DeleteStorageLocationAsync_WithoutStockOrHistory_DeletesLocation()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        var location = await app.CreateLocationAsync(
            app.Warehouse.Id, "LOC-A");

        // Act
        var deleted = await app.Service.DeleteStorageLocationAsync(
            location.Id);

        // Assert
        Assert.True(deleted);
        Assert.False(
            await app.Db.StorageLocations.AnyAsync(
                x => x.Id == location.Id));
    }

    [Fact]
    public async Task DeleteStorageLocationAsync_WithStockBalance_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        var location = await app.CreateLocationAsync(
            app.Warehouse.Id, "LOC-A");
        await app.ReceiveStockAsync(location.Id, 5m);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.DeleteStorageLocationAsync(location.Id));

        Assert.Contains("stock balance", exception.Message);
        Assert.True(
            await app.Db.StorageLocations.AnyAsync(
                x => x.Id == location.Id));
    }

    [Fact]
    public async Task DeleteStorageLocationAsync_WithTransactionHistory_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();
        var location = await app.CreateLocationAsync(
            app.Warehouse.Id, "LOC-A");

        var transaction = new InventoryStockTransaction(
            app.Item.Id,
            InventoryStockTransactionType.StockIn,
            1m,
            0m,
            1m,
            "REF-HISTORY");
        transaction.AssignStorageLocation(location.Id);
        app.Db.InventoryStockTransactions.Add(transaction);
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.DeleteStorageLocationAsync(location.Id));

        Assert.Contains("transaction history", exception.Message);
        Assert.True(
            await app.Db.StorageLocations.AnyAsync(
                x => x.Id == location.Id));
    }

    [Fact]
    public async Task DeleteStorageLocationAsync_UnknownLocation_ReturnsFalse()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();

        // Act
        var deleted = await app.Service.DeleteStorageLocationAsync(
            Guid.NewGuid());

        // Assert
        Assert.False(deleted);
    }

    [Fact]
    public async Task DeleteStorageLocationAsync_EmptyId_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await StorageLocationTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.DeleteStorageLocationAsync(Guid.Empty));
    }

    private sealed class StorageLocationTestApp : IAsyncDisposable
    {
        private StorageLocationTestApp(
            InventoryDbContext db,
            InventoryService service,
            Warehouse warehouse,
            Warehouse otherWarehouse,
            InventoryItem item)
        {
            Db = db;
            Service = service;
            Warehouse = warehouse;
            OtherWarehouse = otherWarehouse;
            Item = item;
        }

        public InventoryDbContext Db { get; }

        public InventoryService Service { get; }

        public Warehouse Warehouse { get; }

        public Warehouse OtherWarehouse { get; }

        public InventoryItem Item { get; }

        public static async Task<StorageLocationTestApp> CreateAsync()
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
            var otherWarehouse = await service.CreateWarehouseAsync(
                new CreateWarehouseRequest("WH-002", "Other Warehouse"));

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

            return new StorageLocationTestApp(
                db,
                service,
                warehouse,
                otherWarehouse,
                item);
        }

        public Task<StorageLocation> CreateLocationAsync(
            Guid warehouseId,
            string code)
        {
            return Service.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    warehouseId,
                    code,
                    "Storage Location"));
        }

        public Task ReceiveStockAsync(Guid storageLocationId, decimal quantity)
        {
            return Service.ReceiveStockAtLocationAsync(
                new ReceiveStockAtLocationRequest(
                    Item.Id,
                    storageLocationId,
                    quantity,
                    $"REF-{storageLocationId:N}"));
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
