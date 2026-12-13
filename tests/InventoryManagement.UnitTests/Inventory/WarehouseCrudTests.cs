using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Inventory;

public class WarehouseCrudTests
{
    [Fact]
    public async Task CreateWarehouseAsync_ValidRequest_NormalizesCodeAndTrimsFields()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();

        // Act
        var warehouse = await app.Service.CreateWarehouseAsync(
            new CreateWarehouseRequest(
                "  wh-001  ",
                "  Main Warehouse  ",
                "  Central storage  "));

        // Assert
        Assert.Equal("WH-001", warehouse.Code);
        Assert.Equal("Main Warehouse", warehouse.Name);
        Assert.Equal("Central storage", warehouse.Description);
        Assert.True(warehouse.IsActive);
        Assert.Single(await app.Db.Warehouses.ToListAsync());
    }

    [Fact]
    public async Task CreateWarehouseAsync_DuplicateCodeIgnoringCase_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();
        await app.CreateWarehouseAsync("WH-001");

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateWarehouseAsync(
                new CreateWarehouseRequest("wh-001", "Duplicate")));

        Assert.Contains("already exists", exception.Message);
    }

    [Fact]
    public async Task CreateWarehouseAsync_EmptyCode_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.CreateWarehouseAsync(
                new CreateWarehouseRequest("   ", "Main Warehouse")));
    }

    [Fact]
    public async Task CreateWarehouseAsync_EmptyName_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.CreateWarehouseAsync(
                new CreateWarehouseRequest("WH-001", "   ")));
    }

    [Fact]
    public async Task CreateWarehouseAsync_CodeExceedingMaximumLength_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();
        var code = new string('W', 31);

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.CreateWarehouseAsync(
                new CreateWarehouseRequest(code, "Main Warehouse")));
    }

    [Fact]
    public async Task CreateWarehouseAsync_BlankDescription_StoresNull()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();

        // Act
        var warehouse = await app.Service.CreateWarehouseAsync(
            new CreateWarehouseRequest("WH-001", "Main Warehouse", "   "));

        // Assert
        Assert.Null(warehouse.Description);
    }

    [Fact]
    public async Task GetWarehousesAndGetById_ReturnPersistedWarehouses()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();
        var warehouse = await app.CreateWarehouseAsync("WH-001");

        // Act
        var warehouses = await app.Service.GetWarehousesAsync();
        var fetched = await app.Service.GetWarehouseByIdAsync(warehouse.Id);

        // Assert
        Assert.Single(warehouses);
        Assert.NotNull(fetched);
        Assert.Equal(warehouse.Id, fetched.Id);
    }

    [Fact]
    public async Task GetWarehouseByIdAsync_EmptyId_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.GetWarehouseByIdAsync(Guid.Empty));
    }

    [Fact]
    public async Task UpdateWarehouseAsync_ChangesDetailsAndPreservesCode()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();
        var warehouse = await app.CreateWarehouseAsync("WH-001");

        // Act
        var updated = await app.Service.UpdateWarehouseAsync(
            warehouse.Id,
            new UpdateWarehouseRequest(
                "  Renamed Warehouse  ",
                "  Updated description  "));

        // Assert
        Assert.NotNull(updated);
        Assert.Equal("WH-001", updated.Code);
        Assert.Equal("Renamed Warehouse", updated.Name);
        Assert.Equal("Updated description", updated.Description);
    }

    [Fact]
    public async Task UpdateWarehouseAsync_EmptyName_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();
        var warehouse = await app.CreateWarehouseAsync("WH-001");

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.UpdateWarehouseAsync(
                warehouse.Id,
                new UpdateWarehouseRequest("   ")));
    }

    [Fact]
    public async Task UpdateWarehouseAsync_UnknownWarehouse_ReturnsNull()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();

        // Act
        var updated = await app.Service.UpdateWarehouseAsync(
            Guid.NewGuid(),
            new UpdateWarehouseRequest("Renamed"));

        // Assert
        Assert.Null(updated);
    }

    [Fact]
    public async Task SetWarehouseActiveStatusAsync_TogglesActiveState()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();
        var warehouse = await app.CreateWarehouseAsync("WH-001");

        // Act
        var deactivated = await app.Service.SetWarehouseActiveStatusAsync(
            warehouse.Id, false);

        // Assert
        Assert.NotNull(deactivated);
        Assert.False(deactivated.IsActive);

        // Act
        var reactivated = await app.Service.SetWarehouseActiveStatusAsync(
            warehouse.Id, true);

        // Assert
        Assert.NotNull(reactivated);
        Assert.True(reactivated.IsActive);
    }

    [Fact]
    public async Task SetWarehouseActiveStatusAsync_EmptyId_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.SetWarehouseActiveStatusAsync(
                Guid.Empty, false));
    }

    [Fact]
    public async Task DeleteWarehouseAsync_WithoutStorageLocations_DeletesWarehouse()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();
        var warehouse = await app.CreateWarehouseAsync("WH-001");

        // Act
        var deleted = await app.Service.DeleteWarehouseAsync(warehouse.Id);

        // Assert
        Assert.True(deleted);
        Assert.False(
            await app.Db.Warehouses.AnyAsync(x => x.Id == warehouse.Id));
    }

    [Fact]
    public async Task DeleteWarehouseAsync_WithStorageLocations_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();
        var warehouse = await app.CreateWarehouseAsync("WH-001");
        var location = await app.CreateStorageLocationAsync(warehouse.Id);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.DeleteWarehouseAsync(warehouse.Id));

        Assert.Contains("storage locations", exception.Message);

        // The warehouse and its storage location must both remain.
        Assert.True(
            await app.Db.Warehouses.AnyAsync(x => x.Id == warehouse.Id));
        Assert.True(
            await app.Db.StorageLocations.AnyAsync(x => x.Id == location.Id));
    }

    [Fact]
    public async Task DeleteWarehouseAsync_UnknownWarehouse_ReturnsFalse()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();

        // Act
        var deleted = await app.Service.DeleteWarehouseAsync(Guid.NewGuid());

        // Assert
        Assert.False(deleted);
    }

    [Fact]
    public async Task DeleteWarehouseAsync_EmptyId_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await WarehouseTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.DeleteWarehouseAsync(Guid.Empty));
    }

    private sealed class WarehouseTestApp : IAsyncDisposable
    {
        private WarehouseTestApp(
            InventoryDbContext db,
            InventoryService service)
        {
            Db = db;
            Service = service;
        }

        public InventoryDbContext Db { get; }

        public InventoryService Service { get; }

        public static async Task<WarehouseTestApp> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<InventoryDbContext>()
                .UseInMemoryDatabase($"inventory-{Guid.NewGuid():N}")
                .Options;

            var db = new InventoryDbContext(options);

            await db.SaveChangesAsync();

            return new WarehouseTestApp(
                db,
                new InventoryService(
                    new InventoryRepository(db),
                    new FakeItemUsageLookup(),
                    InventoryAccessTestData.Provider()));
        }

        public Task<Warehouse> CreateWarehouseAsync(string code)
        {
            return Service.CreateWarehouseAsync(
                new CreateWarehouseRequest(code, "Warehouse"));
        }

        public Task<StorageLocation> CreateStorageLocationAsync(
            Guid warehouseId)
        {
            return Service.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    warehouseId,
                    "LOC-001",
                    "Storage Location"));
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
