using Inventory.Application.Contracts;
using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Inventory;

/// <summary>
/// Verifies that inventory stock mutations raise only controlled events:
/// routine receipts stay silent, low-stock and out-of-stock warnings fire once
/// per downward threshold crossing, transfers and important adjustments notify
/// once, and notification failures never fail a committed stock operation.
/// </summary>
public class InventoryNotificationTriggerTests
{
    [Fact]
    public async Task ReceivingStock_DoesNotNotify()
    {
        await using var app = await StockNotificationTestApp.CreateAsync();

        await app.ReceiveAsync(50m);

        Assert.Empty(app.Sink.Notifications);
    }

    [Fact]
    public async Task IssuingBelowReorderLevel_NotifiesLowStockOnceUntilCrossedAgain()
    {
        await using var app = await StockNotificationTestApp.CreateAsync();
        await app.ReceiveAsync(15m);

        await app.IssueAsync(7m);
        await app.IssueAsync(1m);

        var notification = Assert.Single(app.Sink.Notifications);
        Assert.Equal(InventoryNotificationKind.LowStock, notification.Kind);
        Assert.Equal(app.Item.Id, notification.InventoryItemId);
        Assert.Equal("ITEM-001", notification.ItemCode);
        Assert.Equal(8m, notification.QuantityOnHand);
        Assert.Equal(10m, notification.ReorderLevel);
        Assert.Equal(InventoryAccessTestData.EmployeeId, notification.ActorEmployeeId);
    }

    [Fact]
    public async Task IssuingToZero_NotifiesOutOfStockOnceInsteadOfLowStock()
    {
        await using var app = await StockNotificationTestApp.CreateAsync();
        await app.ReceiveAsync(10m);

        await app.IssueAsync(10m);

        var notification = Assert.Single(app.Sink.Notifications);
        Assert.Equal(InventoryNotificationKind.OutOfStock, notification.Kind);
        Assert.Equal(0m, notification.QuantityOnHand);
    }

    [Fact]
    public async Task BatchIssue_CrossingThreshold_NotifiesOnceAndRepeatIsSilent()
    {
        await using var app = await StockNotificationTestApp.CreateAsync();
        await app.ReceiveAsync(15m);
        var reference = $"ISSUE-{Guid.NewGuid():N}";

        await app.IssueBatchAsync(reference, 7m);
        await app.IssueBatchAsync(reference, 7m);

        var notification = Assert.Single(app.Sink.Notifications);
        Assert.Equal(InventoryNotificationKind.LowStock, notification.Kind);
        Assert.Equal(8m, notification.QuantityOnHand);
    }

    [Fact]
    public async Task Transfer_NotifiesTransferCompletedWithoutStockWarning()
    {
        await using var app = await StockNotificationTestApp.CreateAsync();
        await app.ReceiveAsync(5m);

        await app.TransferAsync(2m);

        var notification = Assert.Single(app.Sink.Notifications);
        Assert.Equal(
            InventoryNotificationKind.StockTransferCompleted,
            notification.Kind);
        Assert.Equal(2m, notification.QuantityChanged);
        Assert.Contains("LOC-A", notification.SourceLocation);
        Assert.Contains("LOC-B", notification.DestinationLocation);
        Assert.Equal("TR-1", notification.ReferenceNumber);
    }

    [Fact]
    public async Task AdjustmentIncreasingStockAboveReorderLevel_DoesNotNotify()
    {
        await using var app = await StockNotificationTestApp.CreateAsync();
        await app.ReceiveAsync(50m);

        await app.AdjustAsync(60m, "Recount");

        Assert.Empty(app.Sink.Notifications);
    }

    [Fact]
    public async Task ImportantAdjustment_NotifiesAdjustmentAndCrossedWarning()
    {
        await using var app = await StockNotificationTestApp.CreateAsync();
        await app.ReceiveAsync(40m);

        await app.AdjustAsync(5m, "Cycle count");

        Assert.Equal(2, app.Sink.Notifications.Count);

        var adjustment = Assert.Single(
            app.Sink.Notifications,
            item => item.Kind == InventoryNotificationKind.StockAdjustmentCompleted);
        Assert.Equal(40m, adjustment.PreviousQuantity);
        Assert.Equal(5m, adjustment.NewQuantity);
        Assert.Contains("LOC-A", adjustment.StorageLocation);
        Assert.Equal("Cycle count", adjustment.Detail);

        var warning = Assert.Single(
            app.Sink.Notifications,
            item => item.Kind == InventoryNotificationKind.LowStock);
        Assert.Equal(5m, warning.QuantityOnHand);
        Assert.Equal(10m, warning.ReorderLevel);
    }

    [Fact]
    public async Task AdjustmentToZero_NotifiesAdjustmentAndOutOfStock()
    {
        await using var app = await StockNotificationTestApp.CreateAsync();
        await app.ReceiveAsync(40m);

        await app.AdjustAsync(0m, "Stock lost");

        Assert.Contains(
            app.Sink.Notifications,
            item => item.Kind == InventoryNotificationKind.StockAdjustmentCompleted);
        var warning = Assert.Single(
            app.Sink.Notifications,
            item => item.Kind == InventoryNotificationKind.OutOfStock);
        Assert.Equal(0m, warning.QuantityOnHand);
    }

    [Fact]
    public async Task NotificationFailure_DoesNotFailCommittedStockIssue()
    {
        await using var app = await StockNotificationTestApp.CreateAsync();
        await app.ReceiveAsync(15m);
        app.Sink.Failure = new InvalidOperationException("Notification down");

        var balance = await app.IssueAsync(7m);

        Assert.Equal(8m, balance.QuantityOnHand);
        Assert.Equal(1, app.Sink.AttemptCount);
    }

    private sealed class RecordingInventoryNotificationSink : IInventoryNotificationSink
    {
        public List<InventoryNotification> Notifications { get; } = [];

        public int AttemptCount { get; private set; }

        public Exception? Failure { get; set; }

        public Task NotifyAsync(
            InventoryNotification notification,
            CancellationToken cancellationToken = default)
        {
            AttemptCount++;

            if (Failure is not null)
                throw Failure;

            Notifications.Add(notification);
            return Task.CompletedTask;
        }
    }

    private sealed class StockNotificationTestApp : IAsyncDisposable
    {
        private StockNotificationTestApp(
            InventoryDbContext db,
            InventoryService service,
            InventoryItem item,
            StorageLocation locationA,
            StorageLocation locationB,
            RecordingInventoryNotificationSink sink)
        {
            Db = db;
            Service = service;
            Item = item;
            LocationA = locationA;
            LocationB = locationB;
            Sink = sink;
        }

        public InventoryDbContext Db { get; }

        public InventoryService Service { get; }

        public InventoryItem Item { get; }

        public StorageLocation LocationA { get; }

        public StorageLocation LocationB { get; }

        public RecordingInventoryNotificationSink Sink { get; }

        public static async Task<StockNotificationTestApp> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<InventoryDbContext>()
                .UseInMemoryDatabase($"inventory-notify-{Guid.NewGuid():N}")
                .Options;
            var db = new InventoryDbContext(options);
            var sink = new RecordingInventoryNotificationSink();
            var service = new InventoryService(
                new InventoryRepository(db),
                new FakeItemUsageLookup(),
                InventoryAccessTestData.Provider(),
                sink);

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
            var warehouse = await service.CreateWarehouseAsync(
                new CreateWarehouseRequest("WH-001", "Main Warehouse"));
            var locationA = await service.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    warehouse.Id, "LOC-A", "Location A"));
            var locationB = await service.CreateStorageLocationAsync(
                new CreateStorageLocationRequest(
                    warehouse.Id, "LOC-B", "Location B"));

            return new StockNotificationTestApp(
                db, service, item, locationA, locationB, sink);
        }

        public Task<InventoryLocationStockBalance> ReceiveAsync(decimal quantity) =>
            Service.ReceiveStockAtLocationAsync(
                new ReceiveStockAtLocationRequest(
                    Item.Id,
                    LocationA.Id,
                    quantity,
                    $"RECEIPT-{Guid.NewGuid():N}"));

        public Task<InventoryLocationStockBalance> IssueAsync(decimal quantity) =>
            Service.IssueStockAtLocationAsync(
                new IssueStockAtLocationRequest(
                    Item.Id,
                    LocationA.Id,
                    quantity,
                    $"ISSUE-{Guid.NewGuid():N}"));

        public Task IssueBatchAsync(string referenceNumber, decimal quantity) =>
            Service.IssueStockAtLocationBatchAsync(
                new IssueStockAtLocationBatchRequest(
                    referenceNumber,
                    [
                        new IssueStockAtLocationBatchItemRequest(
                            Item.Id, LocationA.Id, quantity)
                    ]));

        public Task TransferAsync(decimal quantity) =>
            Service.TransferStockBetweenLocationsAsync(
                new TransferStockRequest(
                    Item.Id,
                    LocationA.Id,
                    LocationB.Id,
                    quantity,
                    "TR-1"));

        public Task<InventoryLocationStockBalance> AdjustAsync(
            decimal newQuantity,
            string remarks) =>
            Service.AdjustStockAtLocationAsync(
                new AdjustStockAtLocationRequest(
                    Item.Id,
                    LocationA.Id,
                    newQuantity,
                    remarks));

        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    private sealed class FakeItemUsageLookup : IInventoryItemUsageLookup
    {
        public Task<bool> IsItemOnOpenRequisitionAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        public Task<bool> IsItemReferencedByHistoryAsync(
            Guid inventoryItemId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }
}
