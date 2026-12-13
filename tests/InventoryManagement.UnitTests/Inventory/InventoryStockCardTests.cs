using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Inventory;

public class InventoryStockCardTests
{
    [Fact]
    public async Task GetStockCardAsync_ReturnsItemInformationWithoutMovements()
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();

        // Act
        var card = await app.Service.GetStockCardAsync(
            app.Item.Id,
            null,
            null,
            null,
            1,
            20);

        // Assert
        Assert.NotNull(card);
        Assert.Equal(app.Item.StockNumber, card.Item.StockNumber);
        Assert.Equal(app.Item.ItemCode, card.Item.ItemCode);
        Assert.Equal(app.Item.Name, card.Item.Name);
        Assert.Equal(app.Item.Description, card.Item.Description);
        Assert.Equal("Pieces", card.Item.UnitOfMeasureName);
        Assert.Equal(10m, card.Item.ReorderPoint);
        Assert.Equal(0, card.TotalCount);
        Assert.Empty(card.Items);
    }

    [Fact]
    public async Task GetStockCardAsync_ReceiptAndIssuance_CalculatesRunningBalances()
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();
        await app.ReceiveAsync(5m);
        await app.IssueAsync(2m);

        // Act
        var card = await app.Service.GetStockCardAsync(
            app.Item.Id,
            null,
            null,
            null,
            1,
            20);
        var items = card.Items.ToArray();

        // Assert
        Assert.Equal(2, card.TotalCount);
        Assert.Equal(2, items.Length);

        var receipt = items[0];
        Assert.Equal("StockIn", receipt.TransactionType);
        Assert.Equal(5m, receipt.ReceiptQuantity);
        Assert.Equal(0m, receipt.IssuanceQuantity);
        Assert.Equal(0m, receipt.AdjustmentQuantity);
        Assert.Equal(5m, receipt.RunningBalance);
        Assert.NotNull(receipt.ReferenceNumber);
        Assert.Null(receipt.Remarks);
        Assert.Null(receipt.Department);

        var issuance = items[1];
        Assert.Equal("StockOut", issuance.TransactionType);
        Assert.Equal(0m, issuance.ReceiptQuantity);
        Assert.Equal(2m, issuance.IssuanceQuantity);
        Assert.Equal(0m, issuance.AdjustmentQuantity);
        Assert.Equal(3m, issuance.RunningBalance);
    }

    [Fact]
    public async Task GetStockCardAsync_MultiplePartialIssuances_CreatesSeparateMovements()
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();
        await app.ReceiveAsync(10m);
        await app.IssueAsync(3m);
        await app.IssueAsync(4m);

        // Act
        var card = await app.Service.GetStockCardAsync(
            app.Item.Id,
            null,
            null,
            null,
            1,
            20);
        var items = card.Items.ToArray();

        // Assert
        Assert.Equal(3, card.TotalCount);

        Assert.Equal(10m, items[0].RunningBalance);
        Assert.Equal(7m, items[1].RunningBalance);
        Assert.Equal(3m, items[2].RunningBalance);

        var issueRows = items
            .Where(x => x.TransactionType == "StockOut")
            .ToArray();

        Assert.Equal(
            new decimal[] { 3m, 4m },
            issueRows.Select(x => x.IssuanceQuantity).ToArray());
    }

    [Fact]
    public async Task GetStockCardAsync_PositiveAndNegativeAdjustments()
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();
        await app.ReceiveAsync(5m);
        await app.AdjustAsync(8m, "Count up");
        await app.AdjustAsync(2m, "Count down");

        // Act
        var card = await app.Service.GetStockCardAsync(
            app.Item.Id,
            null,
            null,
            null,
            1,
            20);
        var items = card.Items.ToArray();

        // Assert
        Assert.Equal(3, card.TotalCount);

        Assert.Equal(5m, items[0].RunningBalance);
        Assert.Equal(3m, items[1].AdjustmentQuantity);
        Assert.Equal(8m, items[1].RunningBalance);
        Assert.Equal(-6m, items[2].AdjustmentQuantity);
        Assert.Equal(2m, items[2].RunningBalance);

        Assert.Equal("Count up", items[1].Remarks);
        Assert.Equal("Count down", items[2].Remarks);
    }

    [Fact]
    public async Task GetStockCardAsync_UsesDecimalQuantities()
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();
        await app.ReceiveAsync(2.5m);
        await app.IssueAsync(0.5m);
        await app.AdjustAsync(1.75m, "Cycle count");

        // Act
        var card = await app.Service.GetStockCardAsync(
            app.Item.Id,
            null,
            null,
            null,
            1,
            20);
        var items = card.Items.ToArray();

        // Assert
        Assert.Equal(3, card.TotalCount);

        Assert.Equal(2.5m, items[0].ReceiptQuantity);
        Assert.Equal(2.5m, items[0].RunningBalance);

        Assert.Equal(0.5m, items[1].IssuanceQuantity);
        Assert.Equal(2m, items[1].RunningBalance);

        Assert.Equal(-0.25m, items[2].AdjustmentQuantity);
        Assert.Equal(1.75m, items[2].RunningBalance);
    }

    [Fact]
    public async Task GetStockCardAsync_InternalTransfer_HasZeroNetEffect()
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();
        await app.Service.ReceiveStockAtLocationAsync(
            new ReceiveStockAtLocationRequest(
                app.Item.Id,
                app.LocationA.Id,
                5m,
                "OPEN-A"));
        await app.Service.TransferStockBetweenLocationsAsync(
            new TransferStockRequest(
                app.Item.Id,
                app.LocationA.Id,
                app.LocationB.Id,
                2m,
                "TRANSFER-1"));

        // Act
        var card = await app.Service.GetStockCardAsync(
            app.Item.Id,
            null,
            null,
            null,
            1,
            20);

        // Assert
        Assert.Equal(2, card.TotalCount);

        var items = card.Items.ToArray();

        var receiveIn = Assert.Single(
            items,
            x => x.ReferenceNumber == "OPEN-A");

        var transfer = Assert.Single(
            items,
            x => x.ReferenceNumber == "TRANSFER-1");

        // The receipt is an ordinary receipt with its quantity and
        // running balance.
        Assert.Equal("StockIn", receiveIn.TransactionType);
        Assert.Equal(5m, receiveIn.ReceiptQuantity);
        Assert.Equal(5m, receiveIn.RunningBalance);

        // The internal transfer is identified separately: it is not
        // classified as a StockOut or StockIn, has no quantity
        // columns, and does not change the total balance.
        Assert.Equal("Transfer", transfer.TransactionType);
        Assert.Equal(0m, transfer.ReceiptQuantity);
        Assert.Equal(0m, transfer.IssuanceQuantity);
        Assert.Equal(0m, transfer.AdjustmentQuantity);
        Assert.Equal(5m, transfer.RunningBalance);
    }

    [Fact]
    public async Task GetStockCardAsync_OrdinaryTransactionsSharingReferenceNumber_AreNotTransfers()
    {
        // Arrange: two ordinary movements that share a reference number
        // but have no storage locations, so they are not internal
        // transfers.
        await using var app = await StockCardTestApp.CreateAsync();

        var transactions = new List<InventoryStockTransaction>
        {
            CreateTransaction(
                app.Item.Id,
                InventoryStockTransactionType.StockIn,
                5m,
                0m,
                5m,
                "SHARED-1",
                new DateTime(2026, 1, 5, 12, 0, 0, DateTimeKind.Utc)),
            CreateTransaction(
                app.Item.Id,
                InventoryStockTransactionType.StockOut,
                2m,
                5m,
                3m,
                "SHARED-1",
                new DateTime(2026, 1, 6, 12, 0, 0, DateTimeKind.Utc))
        };

        await app.Db.InventoryStockTransactions.AddRangeAsync(transactions);
        await app.Db.SaveChangesAsync();

        // Act
        var card = await app.Service.GetStockCardAsync(
            app.Item.Id,
            null,
            null,
            null,
            1,
            20);
        var items = card.Items.ToArray();

        // Assert
        Assert.Equal(2, card.TotalCount);

        var receipt = Assert.Single(items, x => x.TransactionType == "StockIn");
        Assert.Equal(5m, receipt.ReceiptQuantity);
        Assert.Equal(5m, receipt.RunningBalance);

        var issuance = Assert.Single(items, x => x.TransactionType == "StockOut");
        Assert.Equal(2m, issuance.IssuanceQuantity);
        Assert.Equal(3m, issuance.RunningBalance);
    }

    [Fact]
    public async Task GetStockCardAsync_OpeningBalanceIncludesMovementsBeforeStartDate()
    {
        // Arrange: seed three movements with explicit dates.
        await using var app = await StockCardTestApp.CreateAsync();

        var transactions = new List<InventoryStockTransaction>
        {
            CreateTransaction(
                app.Item.Id,
                InventoryStockTransactionType.StockIn,
                10m,
                0m,
                10m,
                "OPEN-1",
                new DateTime(2026, 1, 5, 12, 0, 0, DateTimeKind.Utc)),
            CreateTransaction(
                app.Item.Id,
                InventoryStockTransactionType.StockOut,
                4m,
                10m,
                6m,
                "ISS-1",
                new DateTime(2026, 2, 10, 12, 0, 0, DateTimeKind.Utc)),
            CreateTransaction(
                app.Item.Id,
                InventoryStockTransactionType.Adjustment,
                3m,
                6m,
                9m,
                null,
                new DateTime(2026, 3, 15, 12, 0, 0, DateTimeKind.Utc))
        };

        await app.Db.InventoryStockTransactions.AddRangeAsync(transactions);
        await app.Db.SaveChangesAsync();

        // Act: start after the first movement, so the opening balance
        // must include the first movement (10).
        var card = await app.Service.GetStockCardAsync(
            app.Item.Id,
            null,
            new DateTime(2026, 2, 1),
            null,
            1,
            20);
        var items = card.Items.ToArray();

        // Assert
        Assert.Equal(2, card.TotalCount);

        var first = items[0];
        Assert.Equal(new DateTime(2026, 2, 10, 12, 0, 0, DateTimeKind.Utc), first.TransactionDateUtc);
        Assert.Equal(6m, first.RunningBalance);

        var second = items[1];
        Assert.Equal(new DateTime(2026, 3, 15, 12, 0, 0, DateTimeKind.Utc), second.TransactionDateUtc);
        Assert.Equal(9m, second.RunningBalance);
    }

    [Fact]
    public async Task GetStockCardAsync_DateRangeFiltersMovements()
    {
        // Arrange: seed three movements with explicit dates.
        await using var app = await StockCardTestApp.CreateAsync();

        var transactions = new List<InventoryStockTransaction>
        {
            CreateTransaction(
                app.Item.Id,
                InventoryStockTransactionType.StockIn,
                10m,
                0m,
                10m,
                "OPEN-1",
                new DateTime(2026, 1, 5, 12, 0, 0, DateTimeKind.Utc)),
            CreateTransaction(
                app.Item.Id,
                InventoryStockTransactionType.StockOut,
                4m,
                10m,
                6m,
                "ISS-1",
                new DateTime(2026, 2, 10, 12, 0, 0, DateTimeKind.Utc)),
            CreateTransaction(
                app.Item.Id,
                InventoryStockTransactionType.Adjustment,
                3m,
                6m,
                9m,
                null,
                new DateTime(2026, 3, 15, 12, 0, 0, DateTimeKind.Utc))
        };

        await app.Db.InventoryStockTransactions.AddRangeAsync(transactions);
        await app.Db.SaveChangesAsync();

        // Act
        var card = await app.Service.GetStockCardAsync(
            app.Item.Id,
            null,
            new DateTime(2026, 1, 1),
            new DateTime(2026, 2, 28),
            1,
            20);
        var items = card.Items.ToArray();

        // Assert
        Assert.Equal(2, card.TotalCount);
        Assert.Equal(new DateTime(2026, 1, 5, 12, 0, 0, DateTimeKind.Utc), items[0].TransactionDateUtc);
        Assert.Equal(10m, items[0].RunningBalance);
        Assert.Equal(new DateTime(2026, 2, 10, 12, 0, 0, DateTimeKind.Utc), items[1].TransactionDateUtc);
        Assert.Equal(6m, items[1].RunningBalance);
    }

    [Fact]
    public async Task GetStockCardAsync_PaginationPreservesRunningBalances()
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();
        await app.ReceiveAsync(1m);
        await app.ReceiveAsync(2m);
        await app.ReceiveAsync(3m);

        // Act
        var firstPage = await app.Service.GetStockCardAsync(
            app.Item.Id,
            null,
            null,
            null,
            1,
            2);
        var firstItems = firstPage.Items.ToArray();

        // Assert
        Assert.Equal(3, firstPage.TotalCount);
        Assert.Equal(2, firstItems.Length);
        Assert.Equal(1m, firstItems[0].RunningBalance);
        Assert.Equal(3m, firstItems[1].RunningBalance);

        var secondPage = await app.Service.GetStockCardAsync(
            app.Item.Id,
            null,
            null,
            null,
            2,
            2);
        var secondItems = secondPage.Items.ToArray();

        // Assert: the last row still has the correct cumulative balance.
        Assert.Single(secondItems);
        Assert.Equal(6m, secondItems[0].RunningBalance);
    }

    [Fact]
    public async Task GetStockCardAsync_StockNumberFilter_ReturnsMatchingItem()
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();

        // Act
        var card = await app.Service.GetStockCardAsync(
            null,
            app.OtherItem.StockNumber,
            null,
            null,
            1,
            20);

        // Assert
        Assert.Equal(app.OtherItem.ItemCode, card.Item.ItemCode);
        Assert.Equal(app.OtherItem.StockNumber, card.Item.StockNumber);
    }

    [Fact]
    public async Task GetStockCardAsync_UnknownStockNumber_ThrowsKeyNotFoundException()
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => app.Service.GetStockCardAsync(
                null,
                "999999",
                null,
                null,
                1,
                20));
    }

    [Fact]
    public async Task GetStockCardAsync_UnknownInventoryItemId_ThrowsKeyNotFoundException()
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => app.Service.GetStockCardAsync(
                Guid.NewGuid(),
                null,
                null,
                null,
                1,
                20));
    }

    [Fact]
    public async Task GetStockCardAsync_WithoutIdentifier_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.GetStockCardAsync(
                null,
                null,
                null,
                null,
                1,
                20));
    }

    [Fact]
    public async Task GetStockCardAsync_WithBothIdentifiers_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.GetStockCardAsync(
                app.Item.Id,
                app.Item.StockNumber,
                null,
                null,
                1,
                20));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetStockCardAsync_InvalidPage_ThrowsArgumentOutOfRangeException(int page)
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => app.Service.GetStockCardAsync(
                app.Item.Id,
                null,
                null,
                null,
                page,
                20));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task GetStockCardAsync_InvalidPageSize_ThrowsArgumentOutOfRangeException(int pageSize)
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => app.Service.GetStockCardAsync(
                app.Item.Id,
                null,
                null,
                null,
                1,
                pageSize));
    }

    [Fact]
    public async Task GetStockCardAsync_InvalidDateRange_ThrowsArgumentException()
    {
        // Arrange
        await using var app = await StockCardTestApp.CreateAsync();

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => app.Service.GetStockCardAsync(
                app.Item.Id,
                null,
                new DateTime(2026, 5, 1),
                new DateTime(2026, 1, 1),
                1,
                20));
    }

    private static void SetCreatedAtUtc(
        InventoryStockTransaction transaction,
        DateTime value)
    {
        var property = typeof(InventoryStockTransaction).GetProperty("CreatedAtUtc");

        var setter = property?.GetSetMethod(nonPublic: true)
            ?? throw new InvalidOperationException(
                "CreatedAtUtc has no accessible setter.");

        setter.Invoke(transaction, new object[] { value });
    }

    private static InventoryStockTransaction CreateTransaction(
        Guid inventoryItemId,
        InventoryStockTransactionType transactionType,
        decimal quantity,
        decimal quantityBefore,
        decimal quantityAfter,
        string? referenceNumber,
        DateTime createdAtUtc)
    {
        var transaction = new InventoryStockTransaction(
            inventoryItemId,
            transactionType,
            quantity,
            quantityBefore,
            quantityAfter,
            referenceNumber);

        SetCreatedAtUtc(transaction, createdAtUtc);

        return transaction;
    }

    private sealed class StockCardTestApp : IAsyncDisposable
    {
        private StockCardTestApp(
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

        public static async Task<StockCardTestApp> CreateAsync()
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
                    "Stock card item",
                    category.Id,
                    unit.Id,
                    "A test item",
                    10m));

            var otherItem = await service.CreateItemAsync(
                new CreateInventoryItemRequest(
                    "ITEM-002",
                    "Other item",
                    category.Id,
                    unit.Id,
                    null,
                    0m));

            var warehouse = await service.CreateWarehouseAsync(
                new CreateWarehouseRequest("WH-001", "Main Warehouse"));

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

            return new StockCardTestApp(
                db,
                service,
                item,
                otherItem,
                locationA,
                locationB);
        }

        public Task ReceiveAsync(
            decimal quantity,
            string? referenceNumber = null)
        {
            return Service.ReceiveStockAtLocationAsync(
                new ReceiveStockAtLocationRequest(
                    Item.Id,
                    LocationA.Id,
                    quantity,
                    referenceNumber ?? $"RECEIPT-{Guid.NewGuid():N}"));
        }

        public Task IssueAsync(
            decimal quantity,
            string? referenceNumber = null)
        {
            return Service.IssueStockAtLocationAsync(
                new IssueStockAtLocationRequest(
                    Item.Id,
                    LocationA.Id,
                    quantity,
                    referenceNumber ?? $"ISSUE-{Guid.NewGuid():N}"));
        }

        public Task AdjustAsync(decimal newQuantity, string remarks)
        {
            return Service.AdjustStockAtLocationAsync(
                new AdjustStockAtLocationRequest(
                    Item.Id,
                    LocationA.Id,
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
