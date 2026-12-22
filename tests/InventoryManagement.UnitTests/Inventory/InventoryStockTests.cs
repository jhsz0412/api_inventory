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
    public async Task StockReceipt_CalledTwice_AccumulatesQuantityAndHistory()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.ReceiveAsync(5m);

        // Act
        var balance = await app.ReceiveAsync(3m);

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
    public async Task StockReceipt_NonPositiveQuantity_ThrowsArgumentException(
        decimal quantity)
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.ReceiveAsync(quantity));
    }

    [Fact]
    public async Task StockReceipt_InactiveItem_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        app.Item.Deactivate();
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.ReceiveAsync(1m));

        Assert.Contains("inactive", exception.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task StockIssue_NonPositiveQuantity_ThrowsArgumentException(
        decimal quantity)
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.IssueAsync(quantity));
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
    public async Task StockIssue_WithoutLocationBalance_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.IssueAsync(1m));
    }

    [Fact]
    public async Task StockAdjustment_WithRemarks_RecordsAuditTransaction()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.ReceiveAsync(5m);

        // Act
        var balance = await app.AdjustAsync(2m, "  Cycle count  ");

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
    public async Task StockAdjustment_WithoutRemarks_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.ReceiveAsync(5m);

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.AdjustAsync(2m, "   "));
    }

    [Fact]
    public async Task StockAdjustment_SameQuantity_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.ReceiveAsync(5m);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.AdjustAsync(5m, "No change"));
    }

    [Fact]
    public async Task StockAdjustment_NegativeQuantity_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.ReceiveAsync(5m);

        // Act and assert
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => app.AdjustAsync(-1m, "Invalid"));
    }

    [Fact]
    public async Task StockAdjustment_InactiveItem_ThrowsInvalidOperationException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.ReceiveAsync(5m);

        app.Item.Deactivate();
        await app.Db.SaveChangesAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => app.AdjustAsync(2m, "Cycle count"));

        Assert.Contains("inactive", exception.Message);
    }

    [Fact]
    public async Task GetStockBalanceSummariesAsync_ReturnsEveryItemWithStatus()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.ReceiveAsync(5m);

        // Act
        var summaries = await app.Service.GetStockBalanceSummariesAsync(
            null, null);

        // Assert
        Assert.Equal(2, summaries.Count);

        var item = summaries.Single(
            x => x.InventoryItemId == app.Item.Id);

        Assert.Equal(5m, item.QuantityOnHand);
        Assert.Equal(10m, item.ReorderLevel);
        Assert.Equal(app.Item.StockNumber, item.StockNumber);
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
        await app.ReceiveAsync(11m);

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
        await app.ReceiveAsync(10m);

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
        await app.ReceiveAsync(5m);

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
    public async Task GetStockByBarcodeAsync_TrimsBarcodeAndReturnsStockSummary()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        await app.ReceiveAsync(5m);

        // Act
        var summary = await app.Service.GetStockByBarcodeAsync(
            $"  {app.Item.StockNumber}  ");

        // Assert
        Assert.Equal(app.Item.Id, summary.InventoryItemId);
        Assert.Equal(app.Item.ItemCode, summary.ItemCode);
        Assert.Equal(app.Item.StockNumber, summary.StockNumber);
        Assert.Equal(5m, summary.QuantityOnHand);
        Assert.Equal(InventoryStockStatuses.LowStock, summary.Status);
    }

    [Fact]
    public async Task GetStockByBarcodeAsync_InactiveItem_IsReturnedWithBarcode()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();
        app.OtherItem.Deactivate();
        await app.Db.SaveChangesAsync();

        // Act
        var summary = await app.Service.GetStockByBarcodeAsync(
            app.OtherItem.StockNumber);

        // Assert
        Assert.Equal(app.OtherItem.Id, summary.InventoryItemId);
        Assert.Equal(app.OtherItem.StockNumber, summary.StockNumber);
        Assert.False(summary.IsActive);
        Assert.Equal(InventoryStockStatuses.OutOfStock, summary.Status);
    }

    [Fact]
    public async Task GetStockByBarcodeAsync_UnknownBarcode_ThrowsKeyNotFoundException()
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act and assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => app.Service.GetStockByBarcodeAsync("999999"));

        Assert.Contains("999999", exception.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("ABCDEF")]
    public async Task GetStockByBarcodeAsync_InvalidBarcode_ThrowsArgumentException(
        string barcode)
    {
        // Arrange
        await using var app = await StockTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.GetStockByBarcodeAsync(barcode));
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

    [Fact]
    public void InventoryServiceInterface_ExposesOnlyLocationAwareStockMutations()
    {
        var methodNames = typeof(IInventoryService)
            .GetMethods()
            .Select(method => method.Name)
            .ToHashSet();

        // Aggregate-only mutations changed the aggregate balance without
        // identifying a storage location, so they must no longer exist.
        Assert.DoesNotContain("ReceiveStockAsync", methodNames);
        Assert.DoesNotContain("IssueStockAsync", methodNames);
        Assert.DoesNotContain("AdjustStockAsync", methodNames);
        Assert.DoesNotContain("IssueStockBatchAsync", methodNames);

        Assert.Contains("ReceiveStockAtLocationAsync", methodNames);
        Assert.Contains("IssueStockAtLocationAsync", methodNames);
        Assert.Contains("AdjustStockAtLocationAsync", methodNames);
        Assert.Contains("IssueStockAtLocationBatchAsync", methodNames);
        Assert.Contains("TransferStockBetweenLocationsAsync", methodNames);
    }

    private sealed class StockTestApp : IAsyncDisposable
    {
        private StockTestApp(
            InventoryDbContext db,
            InventoryService service,
            InventoryItem item,
            InventoryItem otherItem,
            StorageLocation location)
        {
            Db = db;
            Service = service;
            Item = item;
            OtherItem = otherItem;
            Location = location;
        }

        public InventoryDbContext Db { get; }

        public InventoryService Service { get; }

        public InventoryItem Item { get; }

        public InventoryItem OtherItem { get; }

        public StorageLocation Location { get; }

        public static async Task<StockTestApp> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<InventoryDbContext>()
                .UseInMemoryDatabase($"inventory-{Guid.NewGuid():N}")
                .Options;

            var db = new InventoryDbContext(options);
            var service = new InventoryService(
                new InventoryRepository(db),
                new FakeItemUsageLookup(),
                InventoryAccessTestData.Provider());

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

            var warehouse = await service.CreateWarehouseAsync(
                new CreateWarehouseRequest("WH-001", "Main Warehouse"));

            var location = await service.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    warehouse.Id,
                    "LOC-A",
                    "Location A"));

            return new StockTestApp(db, service, item, otherItem, location);
        }

        public Task<InventoryLocationStockBalance> ReceiveAsync(decimal quantity)
        {
            return Service.ReceiveStockAtLocationAsync(
                new ReceiveStockAtLocationRequest(
                    Item.Id,
                    Location.Id,
                    quantity,
                    $"RECEIPT-{Guid.NewGuid():N}"));
        }

        public Task<InventoryLocationStockBalance> IssueAsync(decimal quantity)
        {
            return Service.IssueStockAtLocationAsync(
                new IssueStockAtLocationRequest(
                    Item.Id,
                    Location.Id,
                    quantity,
                    $"ISSUE-{Guid.NewGuid():N}"));
        }

        public Task<InventoryLocationStockBalance> AdjustAsync(
            decimal newQuantity,
            string remarks)
        {
            return Service.AdjustStockAtLocationAsync(
                new AdjustStockAtLocationRequest(
                    Item.Id,
                    Location.Id,
                    newQuantity,
                    remarks));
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
