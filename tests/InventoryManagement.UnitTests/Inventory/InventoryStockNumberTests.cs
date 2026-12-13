using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Inventory;

public class InventoryStockNumberTests
{
    [Fact]
    public async Task CreateItemAsync_AssignsSequentialSixDigitStockNumbers()
    {
        // Arrange
        await using var app = await StockNumberTestApp.CreateAsync();

        // Act
        var first = await app.CreateItemAsync("ITEM-001");
        var second = await app.CreateItemAsync("ITEM-002");
        var third = await app.CreateItemAsync("ITEM-003");

        // Assert
        Assert.Equal("000001", first.StockNumber);
        Assert.Equal("000002", second.StockNumber);
        Assert.Equal("000003", third.StockNumber);

        Assert.All(
            new[] { first, second, third },
            item => Assert.Matches("^[0-9]{6}$", item.StockNumber));
    }

    [Fact]
    public async Task CreateItemAsync_PreservesLeadingZerosInPersistence()
    {
        // Arrange
        await using var app = await StockNumberTestApp.CreateAsync();

        // Act
        var item = await app.CreateItemAsync("ITEM-001");

        var persisted = await app.Db.InventoryItems
            .AsNoTracking()
            .SingleAsync(x => x.Id == item.Id);

        var fetched = await app.Service.GetItemByIdAsync(item.Id);

        // Assert
        Assert.Equal("000001", item.StockNumber);
        Assert.Equal("000001", persisted.StockNumber);
        Assert.Equal("000001", fetched!.StockNumber);

        var listed = await app.Service.GetItemsAsync();
        Assert.Equal("000001", Assert.Single(listed).StockNumber);
    }

    [Fact]
    public async Task UpdateItemAsync_DoesNotChangeStockNumber()
    {
        // Arrange
        await using var app = await StockNumberTestApp.CreateAsync();
        var item = await app.CreateItemAsync("ITEM-001");

        // Act
        var updated = await app.Service.UpdateItemAsync(
            item.Id,
            new UpdateInventoryItemRequest(
                "Renamed item",
                app.Category.Id,
                app.Unit.Id,
                "Updated description",
                5m,
                "ITEM-009"));

        // Assert
        Assert.NotNull(updated);
        Assert.Equal("ITEM-009", updated.ItemCode);
        Assert.Equal("000001", updated.StockNumber);

        var persisted = await app.Db.InventoryItems
            .AsNoTracking()
            .SingleAsync(x => x.Id == item.Id);

        Assert.Equal("000001", persisted.StockNumber);
    }

    [Fact]
    public async Task PermanentlyDeleteItemAsync_DoesNotReuseStockNumber()
    {
        // Arrange
        await using var app = await StockNumberTestApp.CreateAsync();
        var deleted = await app.CreateItemAsync("ITEM-001");
        Assert.Equal("000001", deleted.StockNumber);

        // Act
        await app.Service.DeactivateItemAsync(deleted.Id);
        Assert.True(
            await app.Service.PermanentlyDeleteItemAsync(deleted.Id));

        var replacement = await app.CreateItemAsync("ITEM-002");

        // Assert
        Assert.Equal("000002", replacement.StockNumber);

        var sequence = await app.Db.InventoryItemNumberSequences
            .AsNoTracking()
            .SingleAsync(
                x => x.Id == InventoryItemNumberSequence.SingletonId);

        Assert.Equal(2, sequence.LastNumber);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("1")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12A456")]
    [InlineData("00001 ")]
    public void InventoryItem_InvalidStockNumber_ThrowsArgumentException(
        string stockNumber)
    {
        var exception = Assert.Throws<ArgumentException>(
            () => new InventoryItem(
                "ITEM-001",
                stockNumber,
                "Bond Paper",
                Guid.NewGuid(),
                Guid.NewGuid()));

        Assert.Contains("Stock number", exception.Message);
    }

    [Fact]
    public void InventoryItem_StockNumberIsImmutableAfterCreation()
    {
        var item = new InventoryItem(
            "ITEM-001",
            "000001",
            "Bond Paper",
            Guid.NewGuid(),
            Guid.NewGuid());

        var property = typeof(InventoryItem)
            .GetProperty(nameof(InventoryItem.StockNumber));

        Assert.NotNull(property);
        Assert.Null(property.GetSetMethod(nonPublic: false));
        Assert.True(property.GetSetMethod(nonPublic: true)!.IsPrivate);
        Assert.Equal("000001", item.StockNumber);
    }

    [Fact]
    public void CreateAndUpdateRequests_DoNotAcceptStockNumber()
    {
        Assert.Null(
            typeof(CreateInventoryItemRequest)
                .GetProperty(nameof(InventoryItem.StockNumber)));

        Assert.Null(
            typeof(UpdateInventoryItemRequest)
                .GetProperty(nameof(InventoryItem.StockNumber)));
    }

    [Fact]
    public void Model_EnforcesUniqueStockNumber()
    {
        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseInMemoryDatabase($"inventory-model-{Guid.NewGuid():N}")
            .Options;

        using var db = new InventoryDbContext(options);

        var entityType = db.Model.FindEntityType(typeof(InventoryItem));

        Assert.NotNull(entityType);

        var index = entityType.GetIndexes()
            .Single(x =>
                x.Properties.Count == 1 &&
                x.Properties[0].Name == nameof(InventoryItem.StockNumber));

        Assert.True(index.IsUnique);

        var property = entityType.FindProperty(
            nameof(InventoryItem.StockNumber));

        Assert.NotNull(property);
        Assert.Equal(6, property.GetMaxLength());
        Assert.False(property.IsNullable);
    }

    [Fact]
    public void FormatStockNumber_EnforcesSixDigitRange()
    {
        Assert.Equal("000001", InventoryItemNumberSequence.FormatStockNumber(1));
        Assert.Equal(
            "999999",
            InventoryItemNumberSequence.FormatStockNumber(999999));

        Assert.Throws<ArgumentOutOfRangeException>(
            () => InventoryItemNumberSequence.FormatStockNumber(0));

        Assert.Throws<ArgumentOutOfRangeException>(
            () => InventoryItemNumberSequence.FormatStockNumber(1000000));
    }

    [Fact]
    public void GetNextStockNumber_AdvancesTheCounter()
    {
        var sequence = new InventoryItemNumberSequence(
            InventoryItemNumberSequence.SingletonId);

        Assert.Equal("000001", sequence.GetNextStockNumber());
        Assert.Equal("000002", sequence.GetNextStockNumber());
        Assert.Equal(2, sequence.LastNumber);
    }

    private sealed class StockNumberTestApp : IAsyncDisposable
    {
        private StockNumberTestApp(
            InventoryDbContext db,
            InventoryService service,
            InventoryCategory category,
            UnitOfMeasure unit)
        {
            Db = db;
            Service = service;
            Category = category;
            Unit = unit;
        }

        public InventoryDbContext Db { get; }

        public InventoryService Service { get; }

        public InventoryCategory Category { get; }

        public UnitOfMeasure Unit { get; }

        public static async Task<StockNumberTestApp> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<InventoryDbContext>()
                .UseInMemoryDatabase($"inventory-stock-{Guid.NewGuid():N}")
                .Options;

            var db = new InventoryDbContext(options);
            var category = new InventoryCategory("CAT-001", "Category");
            var unit = new UnitOfMeasure("PCS", "Pieces");

            db.InventoryCategories.Add(category);
            db.UnitsOfMeasure.Add(unit);
            await db.SaveChangesAsync();

            return new StockNumberTestApp(
                db,
                new InventoryService(
                    new InventoryRepository(db),
                    new FakeItemUsageLookup(),
                    InventoryAccessTestData.Provider()),
                category,
                unit);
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
