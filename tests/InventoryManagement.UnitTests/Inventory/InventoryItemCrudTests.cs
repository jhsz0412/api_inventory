using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Inventory;

public class InventoryItemCrudTests
{
    [Fact]
    public async Task CreateItemAsync_ValidRequest_NormalizesCodeAndName()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();

        // Act
        var item = await app.Service.CreateItemAsync(
            new CreateInventoryItemRequest(
                "  item-001  ",
                "  Bond Paper  ",
                app.Category.Id,
                app.Unit.Id,
                "  A4, 80 gsm  ",
                10m));

        // Assert
        Assert.Equal("ITEM-001", item.ItemCode);
        Assert.Equal("Bond Paper", item.Name);
        Assert.Equal("A4, 80 gsm", item.Description);
        Assert.Equal(10m, item.ReorderLevel);
        Assert.True(item.IsActive);
        Assert.Single(await app.Db.InventoryItems.ToListAsync());
    }

    [Fact]
    public async Task CreateItemAsync_DuplicateCode_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        await app.CreateItemAsync("ITEM-001");

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateItemAsync(
                new CreateInventoryItemRequest(
                    "item-001",
                    "Duplicate",
                    app.Category.Id,
                    app.Unit.Id,
                    null,
                    0m)));

        Assert.Contains("already exists", exception.Message);
    }

    [Fact]
    public async Task CreateItemAsync_UnknownCategory_ThrowsKeyNotFoundException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => app.Service.CreateItemAsync(
                new CreateInventoryItemRequest(
                    "ITEM-001",
                    "Bond Paper",
                    Guid.NewGuid(),
                    app.Unit.Id,
                    null,
                    0m)));
    }

    [Fact]
    public async Task CreateItemAsync_EmptyCategory_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.CreateItemAsync(
                new CreateInventoryItemRequest(
                    "ITEM-001",
                    "Bond Paper",
                    Guid.Empty,
                    app.Unit.Id,
                    null,
                    0m)));
    }

    [Fact]
    public async Task CreateItemAsync_InactiveCategory_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var category = new InventoryCategory("OLD", "Retired");
        category.Deactivate();
        app.Db.InventoryCategories.Add(category);
        await app.Db.SaveChangesAsync();

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateItemAsync(
                new CreateInventoryItemRequest(
                    "ITEM-001",
                    "Bond Paper",
                    category.Id,
                    app.Unit.Id,
                    null,
                    0m)));
    }

    [Fact]
    public async Task CreateItemAsync_InactiveUnitOfMeasure_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var unit = new UnitOfMeasure("OLD", "Retired unit");
        unit.Deactivate();
        app.Db.UnitsOfMeasure.Add(unit);
        await app.Db.SaveChangesAsync();

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.CreateItemAsync(
                new CreateInventoryItemRequest(
                    "ITEM-001",
                    "Bond Paper",
                    app.Category.Id,
                    unit.Id,
                    null,
                    0m)));
    }

    [Fact]
    public async Task GetItemsAndGetById_ReturnPersistedItems()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");

        // Act
        var items = await app.Service.GetItemsAsync();
        var fetched = await app.Service.GetItemByIdAsync(item.Id);

        // Assert
        Assert.Single(items);
        Assert.NotNull(fetched);
        Assert.Equal(item.Id, fetched.Id);
    }

    [Fact]
    public async Task GetItemByIdAsync_EmptyId_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.GetItemByIdAsync(Guid.Empty));
    }

    [Fact]
    public async Task UpdateItemAsync_ChangesMutableFieldsAndPreservesCode()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");

        var otherCategory = new InventoryCategory("SUP", "Supplies");
        var otherUnit = new UnitOfMeasure("BOX", "Box");
        app.Db.InventoryCategories.Add(otherCategory);
        app.Db.UnitsOfMeasure.Add(otherUnit);
        await app.Db.SaveChangesAsync();

        // Act
        var updated = await app.Service.UpdateItemAsync(
            item.Id,
            new UpdateInventoryItemRequest(
                "  Updated name  ",
                otherCategory.Id,
                otherUnit.Id,
                "  Updated description  ",
                25m));

        // Assert
        Assert.NotNull(updated);
        Assert.Equal("ITEM-001", updated.ItemCode);
        Assert.Equal("Updated name", updated.Name);
        Assert.Equal("Updated description", updated.Description);
        Assert.Equal(otherCategory.Id, updated.CategoryId);
        Assert.Equal(otherUnit.Id, updated.UnitOfMeasureId);
        Assert.Equal(25m, updated.ReorderLevel);
    }

    [Fact]
    public async Task UpdateItemAsync_ItemCodeProvided_ChangesAndNormalizesCode()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");

        // Act
        var updated = await app.Service.UpdateItemAsync(
            item.Id,
            new UpdateInventoryItemRequest(
                item.Name,
                item.CategoryId,
                item.UnitOfMeasureId,
                item.Description,
                item.ReorderLevel,
                "  item-009  "));

        // Assert
        Assert.NotNull(updated);
        Assert.Equal("ITEM-009", updated.ItemCode);
    }

    [Fact]
    public async Task UpdateItemAsync_DuplicateItemCode_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var first = await app.CreateItemAsync("ITEM-001");
        await app.CreateItemAsync("ITEM-002");

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.UpdateItemAsync(
                first.Id,
                new UpdateInventoryItemRequest(
                    first.Name,
                    first.CategoryId,
                    first.UnitOfMeasureId,
                    first.Description,
                    first.ReorderLevel,
                    "item-002")));

        Assert.Contains("already exists", exception.Message);
    }

    [Fact]
    public async Task UpdateItemAsync_KeepsExistingInactiveReference_ButRejectsNewInactiveReference()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");

        app.Category.Deactivate();
        await app.Db.SaveChangesAsync();

        // A save that leaves the existing inactive category in place is allowed.
        var updated = await app.Service.UpdateItemAsync(
            item.Id,
            new UpdateInventoryItemRequest(
                "Updated name",
                item.CategoryId,
                item.UnitOfMeasureId,
                null,
                0m));

        Assert.NotNull(updated);

        // Another item cannot be moved to the inactive category.
        var activeCategory = new InventoryCategory("SUP", "Supplies");
        app.Db.InventoryCategories.Add(activeCategory);
        await app.Db.SaveChangesAsync();

        var other = await app.Service.CreateItemAsync(
            new CreateInventoryItemRequest(
                "ITEM-002",
                "Other item",
                activeCategory.Id,
                app.Unit.Id,
                null,
                0m));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.UpdateItemAsync(
                other.Id,
                new UpdateInventoryItemRequest(
                    other.Name,
                    app.Category.Id,
                    other.UnitOfMeasureId,
                    null,
                    0m)));
    }

    [Fact]
    public async Task UpdateItemAsync_UnknownItem_ReturnsNull()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();

        // Act
        var updated = await app.Service.UpdateItemAsync(
            Guid.NewGuid(),
            new UpdateInventoryItemRequest(
                "Name",
                app.Category.Id,
                app.Unit.Id,
                null,
                0m));

        // Assert
        Assert.Null(updated);
    }

    [Fact]
    public async Task DeactivateItemAsync_WithoutStockOrOpenRequisition_DeactivatesItem()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");

        // Act
        var deactivated = await app.Service.DeactivateItemAsync(item.Id);

        // Assert
        Assert.True(deactivated);
        Assert.False(item.IsActive);
    }

    [Fact]
    public async Task DeactivateItemAsync_WithStockOnHand_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");
        await app.ReceiveStockAsync(item.Id, 5m);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.DeactivateItemAsync(item.Id));

        Assert.Contains("still has", exception.Message);
    }

    [Fact]
    public async Task DeactivateItemAsync_ReferencedByOpenRequisition_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");
        app.Usage.IsOnOpenRequisition = true;

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.DeactivateItemAsync(item.Id));

        Assert.Contains("open requisition", exception.Message);
    }

    [Fact]
    public async Task RestoreItemAsync_InactiveItem_ReactivatesIt()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");
        await app.Service.DeactivateItemAsync(item.Id);

        // Act
        var restored = await app.Service.RestoreItemAsync(item.Id);

        // Assert
        Assert.True(restored);
        Assert.True(item.IsActive);
    }

    [Fact]
    public async Task RestoreItemAsync_InactiveCategory_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");
        await app.Service.DeactivateItemAsync(item.Id);

        app.Category.Deactivate();
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.RestoreItemAsync(item.Id));

        Assert.Contains("category", exception.Message);
    }

    [Fact]
    public async Task PermanentlyDeleteItemAsync_ActiveItem_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.PermanentlyDeleteItemAsync(item.Id));
    }

    [Fact]
    public async Task PermanentlyDeleteItemAsync_InactiveItemWithoutHistory_DeletesItem()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");
        await app.Service.DeactivateItemAsync(item.Id);

        // Act
        var deleted = await app.Service.PermanentlyDeleteItemAsync(item.Id);

        // Assert
        Assert.True(deleted);
        Assert.False(
            await app.Db.InventoryItems.AnyAsync(x => x.Id == item.Id));
    }

    [Fact]
    public async Task PermanentlyDeleteItemAsync_WithStockHistory_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");
        await app.ReceiveStockAsync(item.Id, 5m);
        await app.IssueStockAsync(item.Id, 5m);
        await app.Service.DeactivateItemAsync(item.Id);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.PermanentlyDeleteItemAsync(item.Id));

        Assert.Contains("stock balance records", exception.Message);
    }

    [Fact]
    public async Task PermanentlyDeleteItemAsync_ReferencedByModuleHistory_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");
        await app.Service.DeactivateItemAsync(item.Id);
        app.Usage.IsReferencedByHistory = true;

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.PermanentlyDeleteItemAsync(item.Id));

        Assert.Contains("history", exception.Message);
    }

    [Fact]
    public async Task ReceiveStockAsync_InactiveItem_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");
        item.Deactivate();
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.ReceiveStockAsync(item.Id, 5m));

        Assert.Contains("inactive", exception.Message);
    }

    [Fact]
    public async Task IssueStockBatchAsync_WithInactiveItem_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");
        await app.ReceiveStockAsync(item.Id, 5m);

        item.Deactivate();
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.IssueStockAtLocationBatchAsync(
                new IssueStockAtLocationBatchRequest(
                    "REF-001",
                    [new IssueStockAtLocationBatchItemRequest(
                        item.Id,
                        app.Location.Id,
                        1m)])));

        Assert.Contains("inactive", exception.Message);
    }

    [Fact]
    public async Task AdjustStockAsync_InactiveItem_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await InventoryTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");
        await app.ReceiveStockAsync(item.Id, 5m);

        item.Deactivate();
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.AdjustStockAtLocationAsync(
                new AdjustStockAtLocationRequest(
                    item.Id,
                    app.Location.Id,
                    2m,
                    "Cycle count")));

        Assert.Contains("inactive", exception.Message);
    }

    private sealed class InventoryTestApp : IAsyncDisposable
    {
        private InventoryTestApp(
            InventoryDbContext db,
            InventoryService service,
            FakeItemUsageLookup usage,
            InventoryCategory category,
            UnitOfMeasure unit,
            StorageLocation location)
        {
            Db = db;
            Service = service;
            Usage = usage;
            Category = category;
            Unit = unit;
            Location = location;
        }

        public InventoryDbContext Db { get; }

        public InventoryService Service { get; }

        public FakeItemUsageLookup Usage { get; }

        public InventoryCategory Category { get; }

        public UnitOfMeasure Unit { get; }

        public StorageLocation Location { get; }

        public static async Task<InventoryTestApp> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<InventoryDbContext>()
                .UseInMemoryDatabase($"inventory-{Guid.NewGuid():N}")
                .Options;

            var db = new InventoryDbContext(options);
            var category = new InventoryCategory("CAT-001", "Category");
            var unit = new UnitOfMeasure("PCS", "Pieces");

            db.InventoryCategories.Add(category);
            db.UnitsOfMeasure.Add(unit);
            await db.SaveChangesAsync();

            var usage = new FakeItemUsageLookup();

            var service = new InventoryService(
                new InventoryRepository(db),
                usage,
                InventoryAccessTestData.Provider());

            var warehouse = await service.CreateWarehouseAsync(
                new CreateWarehouseRequest("WH-001", "Main Warehouse"));

            var location = await service.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    warehouse.Id,
                    "LOC-A",
                    "Location A"));

            return new InventoryTestApp(
                db,
                service,
                usage,
                category,
                unit,
                location);
        }

        public Task<InventoryItem> CreateItemAsync(string code)
        {
            return Service.CreateItemAsync(
                new CreateInventoryItemRequest(
                    code,
                    "Item",
                    Category.Id,
                    Unit.Id,
                    null,
                    0m));
        }

        public Task ReceiveStockAsync(Guid itemId, decimal quantity)
        {
            return Service.ReceiveStockAtLocationAsync(
                new ReceiveStockAtLocationRequest(
                    itemId,
                    Location.Id,
                    quantity,
                    $"REF-{Guid.NewGuid():N}"));
        }

        public Task IssueStockAsync(Guid itemId, decimal quantity)
        {
            return Service.IssueStockAtLocationAsync(
                new IssueStockAtLocationRequest(
                    itemId,
                    Location.Id,
                    quantity,
                    $"REF-{Guid.NewGuid():N}"));
        }

        public ValueTask DisposeAsync()
        {
            return Db.DisposeAsync();
        }
    }

    private sealed class FakeItemUsageLookup : IInventoryItemUsageLookup
    {
        public bool IsOnOpenRequisition { get; set; }

        public bool IsReferencedByHistory { get; set; }

        public Task<bool> IsItemOnOpenRequisitionAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(IsOnOpenRequisition);
        }

        public Task<bool> IsItemReferencedByHistoryAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(IsReferencedByHistory);
        }
    }
}
