using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Inventory;

public class InventoryStockTests
{
    [Fact]
    public async Task ReceiveStockAsync_ValidQuantity_IncreasesBalanceAndRecordsTransaction()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act
        var balance = await app.Service.ReceiveStockAsync(
            app.Item.Id, 5m);

        // Assert
        Assert.Equal(5m, balance.QuantityOnHand);

        var transaction = Assert.Single(
            await app.Service.GetStockTransactionsAsync(app.Item.Id));

        Assert.Equal(
            InventoryStockTransactionType.StockIn,
            transaction.TransactionType);
        Assert.Equal(5m, transaction.Quantity);
        Assert.Equal(0m, transaction.QuantityBefore);
        Assert.Equal(5m, transaction.QuantityAfter);
    }

    [Fact]
    public async Task ReceiveStockAsync_CalledTwice_AccumulatesQuantityAndHistory()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.Service.ReceiveStockAsync(app.Item.Id, 5m);

        // Act
        var balance = await app.Service.ReceiveStockAsync(
            app.Item.Id, 3m);

        // Assert
        Assert.Equal(8m, balance.QuantityOnHand);

        var transactions =
            await app.Service.GetStockTransactionsAsync(app.Item.Id);

        Assert.Equal(2, transactions.Count);

        var latest = transactions.Single(
            x => x.QuantityBefore == 5m);

        Assert.Equal(8m, latest.QuantityAfter);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ReceiveStockAsync_NonPositiveQuantity_ThrowsArgumentOutOfRangeException(
        decimal quantity)
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => app.Service.ReceiveStockAsync(app.Item.Id, quantity));
    }

    [Fact]
    public async Task ReceiveStockAsync_InactiveItem_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        app.Item.Deactivate();
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.ReceiveStockAsync(app.Item.Id, 1m));

        Assert.Contains("inactive", exception.Message);
    }

    [Fact]
    public async Task IssueStockAsync_WithSufficientStock_DecreasesBalanceAndRecordsTransaction()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.Service.ReceiveStockAsync(app.Item.Id, 5m);

        // Act
        var balance = await app.Service.IssueStockAsync(
            app.Item.Id, 2m);

        // Assert
        Assert.Equal(3m, balance.QuantityOnHand);

        var transactions =
            await app.Service.GetStockTransactionsAsync(app.Item.Id);

        var issue = transactions.Single(
            x => x.TransactionType == InventoryStockTransactionType.StockOut);

        Assert.Equal(2m, issue.Quantity);
        Assert.Equal(5m, issue.QuantityBefore);
        Assert.Equal(3m, issue.QuantityAfter);
    }

    [Fact]
    public async Task IssueStockAsync_ExceedingAvailableQuantity_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.Service.ReceiveStockAsync(app.Item.Id, 3m);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.IssueStockAsync(app.Item.Id, 4m));

        Assert.Contains("Insufficient", exception.Message);

        var balance = await app.Service.GetStockBalanceAsync(app.Item.Id);

        Assert.NotNull(balance);
        Assert.Equal(3m, balance.QuantityOnHand);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task IssueStockAsync_NonPositiveQuantity_ThrowsArgumentOutOfRangeException(
        decimal quantity)
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => app.Service.IssueStockAsync(app.Item.Id, quantity));
    }

    [Fact]
    public async Task GetStockBalanceSummariesAsync_ReturnsSummariesOrderedByItemCode()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act
        var summaries = await app.Service.GetStockBalanceSummariesAsync(
            null, null);

        // Assert
        var codes = summaries.Select(x => x.ItemCode).ToArray();

        Assert.Equal(
            codes.OrderBy(code => code, StringComparer.Ordinal),
            codes);
    }

    [Fact]
    public async Task IssueStockAsync_WithoutBalance_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.IssueStockAsync(app.Item.Id, 1m));
    }

    [Fact]
    public async Task AdjustStockAsync_WithRemarks_RecordsAuditTransaction()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.Service.ReceiveStockAsync(app.Item.Id, 5m);

        // Act
        var balance = await app.Service.AdjustStockAsync(
            app.Item.Id,
            new AdjustInventoryStockRequest(2m, "  Cycle count  "));

        // Assert
        Assert.Equal(2m, balance.QuantityOnHand);

        var transactions =
            await app.Service.GetStockTransactionsAsync(app.Item.Id);

        var adjustment = transactions.Single(
            x => x.TransactionType ==
                 InventoryStockTransactionType.Adjustment);

        Assert.Equal(3m, adjustment.Quantity);
        Assert.Equal(5m, adjustment.QuantityBefore);
        Assert.Equal(2m, adjustment.QuantityAfter);
        Assert.Equal("Cycle count", adjustment.Remarks);
    }

    [Fact]
    public async Task AdjustStockAsync_WithoutRemarks_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.Service.ReceiveStockAsync(app.Item.Id, 5m);

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.AdjustStockAsync(
                app.Item.Id,
                new AdjustInventoryStockRequest(2m, "   ")));
    }

    [Fact]
    public async Task AdjustStockAsync_SameQuantity_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.Service.ReceiveStockAsync(app.Item.Id, 5m);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.Service.AdjustStockAsync(
                app.Item.Id,
                new AdjustInventoryStockRequest(5m, "No change")));
    }

    [Fact]
    public async Task AdjustStockAsync_NegativeQuantity_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.Service.ReceiveStockAsync(app.Item.Id, 5m);

        // Act and assert
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => app.Service.AdjustStockAsync(
                app.Item.Id,
                new AdjustInventoryStockRequest(-1m, "Invalid")));
    }

    [Fact]
    public async Task GetStockBalanceSummariesAsync_ReturnsEveryItemWithStatus()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.Service.ReceiveStockAsync(app.Item.Id, 5m);

        // Act
        var summaries = await app.Service.GetStockBalanceSummariesAsync(
            null, null);

        // Assert
        Assert.Equal(2, summaries.Count);

        var item = summaries.Single(
            x => x.InventoryItemId == app.Item.Id);

        Assert.Equal(5m, item.QuantityOnHand);
        Assert.Equal(10m, item.ReorderLevel);
        Assert.Equal(InventoryStockStatuses.LowStock, item.Status);
        Assert.True(item.IsActive);

        var neverStocked = summaries.Single(
            x => x.InventoryItemId == app.OtherItem.Id);

        Assert.Equal(0m, neverStocked.QuantityOnHand);
        Assert.Equal(InventoryStockStatuses.OutOfStock, neverStocked.Status);
        Assert.Null(neverStocked.LastUpdatedUtc);
    }

    [Fact]
    public async Task GetStockBalanceSummariesAsync_WhenQuantityExceedsReorderLevel_IsInStock()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.Service.ReceiveStockAsync(app.Item.Id, 11m);

        // Act
        var summaries = await app.Service.GetStockBalanceSummariesAsync(
            app.Item.Id, null);

        // Assert
        var summary = Assert.Single(summaries);
        Assert.Equal(InventoryStockStatuses.InStock, summary.Status);
    }

    [Fact]
    public async Task GetStockBalanceSummariesAsync_WhenQuantityEqualsReorderLevel_IsLowStock()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.Service.ReceiveStockAsync(app.Item.Id, 10m);

        // Act
        var summaries = await app.Service.GetStockBalanceSummariesAsync(
            app.Item.Id, null);

        // Assert
        var summary = Assert.Single(summaries);
        Assert.Equal(InventoryStockStatuses.LowStock, summary.Status);
    }

    [Fact]
    public async Task GetStockBalanceSummariesAsync_FilteredByStatus_ReturnsMatchingItems()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.Service.ReceiveStockAsync(app.Item.Id, 5m);

        // Act
        var lowStock = await app.Service.GetStockBalanceSummariesAsync(
            null, "low-stock");
        var outOfStock = await app.Service.GetStockBalanceSummariesAsync(
            null, InventoryStockStatuses.OutOfStock);

        // Assert
        Assert.Equal(app.Item.Id, Assert.Single(lowStock).InventoryItemId);
        Assert.Equal(
            app.OtherItem.Id,
            Assert.Single(outOfStock).InventoryItemId);
    }

    [Fact]
    public async Task GetStockBalanceSummariesAsync_FilteredByInventoryItem_ReturnsSingleItem()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act
        var summaries = await app.Service.GetStockBalanceSummariesAsync(
            app.OtherItem.Id, null);

        // Assert
        var summary = Assert.Single(summaries);
        Assert.Equal(app.OtherItem.Id, summary.InventoryItemId);
    }

    [Fact]
    public async Task GetStockBalanceSummariesAsync_UnknownInventoryItem_ThrowsKeyNotFoundException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => app.Service.GetStockBalanceSummariesAsync(
                Guid.NewGuid(), null));
    }

    [Fact]
    public async Task GetStockBalanceSummariesAsync_EmptyInventoryItemId_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.GetStockBalanceSummariesAsync(
                Guid.Empty, null));
    }

    [Fact]
    public async Task GetStockBalanceSummariesAsync_InvalidStatus_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.GetStockBalanceSummariesAsync(
                null, "unknown-status"));
    }

    [Fact]
    public async Task GetStockBalanceSummariesAsync_InactiveItem_IsIncludedAndMarkedInactive()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        app.Item.Deactivate();
        await app.Db.SaveChangesAsync();

        // Act
        var summaries = await app.Service.GetStockBalanceSummariesAsync(
            app.Item.Id, null);

        // Assert
        var summary = Assert.Single(summaries);
        Assert.False(summary.IsActive);
        Assert.Equal(InventoryStockStatuses.OutOfStock, summary.Status);
    }

    [Fact]
    public async Task GetStockTransactionsAsync_UnknownItem_ThrowsKeyNotFoundException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => app.Service.GetStockTransactionsAsync(Guid.NewGuid()));
    }

    private sealed class StockTestApp : IAsyncDisposable
    {
        private StockTestApp(
            InventoryDbContext db,
            InventoryService service,
            InventoryItem item,
            InventoryItem otherItem)
        {
            Db = db;
            Service = service;
            Item = item;
            OtherItem = otherItem;
        }

        public InventoryDbContext Db { get; }

        public InventoryService Service { get; }

        public InventoryItem Item { get; }

        public InventoryItem OtherItem { get; }

        public static async Task<StockTestApp> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<InventoryDbContext>()
                .UseInMemoryDatabase($"inventory-{Guid.NewGuid():N}")
                .Options;

            var db = new InventoryDbContext(options);
            var service = new InventoryService(
                new InventoryRepository(db),
                new FakeItemUsageLookup());

            var category = new InventoryCategory("CAT-001", "Category");
            var unit = new UnitOfMeasure("PCS", "Pieces");
            db.InventoryCategories.Add(category);
            db.UnitsOfMeasure.Add(unit);
            await db.SaveChangesAsync();

            var item = await service.CreateItemAsync(
                new CreateInventoryItemRequest(
                    "ITEM-001",
                    "Low stock item",
                    category.Id,
                    unit.Id,
                    null,
                    10m));

            var otherItem = await service.CreateItemAsync(
                new CreateInventoryItemRequest(
                    "ITEM-002",
                    "Never stocked item",
                    category.Id,
                    unit.Id,
                    null,
                    0m));

            return new StockTestApp(db, service, item, otherItem);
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
