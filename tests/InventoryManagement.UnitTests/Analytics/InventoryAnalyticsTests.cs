using Inventory.Domain.Entities;
using Requisitions.Domain.Entities;

namespace InventoryManagement.UnitTests.Analytics;

public class InventoryAnalyticsTests
{
    [Fact]
    public async Task InventoryAnalytics_CalculatesSnapshotAndPeriodMetrics()
    {
        await using var harness = AnalyticsTestHarness.Create();

        var categoryA = harness.CreateCategory("Office");
        var categoryB = harness.CreateCategory("Cleaning");
        var unit = harness.CreateUnit("PCS", "Piece");
        var warehouse = harness.CreateWarehouse("Main");
        var location = harness.CreateLocation(warehouse, "A-01");
        var otherLocation = harness.CreateLocation(warehouse, "A-02");

        var healthyItem = harness.CreateItem(categoryA, unit, "Ballpen", 5m);
        var lowItem = harness.CreateItem(categoryA, unit, "Paper", 5m);
        var outItem = harness.CreateItem(categoryB, unit, "Soap", 2m);

        harness.SetBalance(healthyItem, 10m);
        harness.SetBalance(lowItem, 3m);
        harness.SetLocationBalance(healthyItem, location, 10m);
        harness.SetLocationBalance(lowItem, location, 3m);

        harness.AddTransaction(
            healthyItem,
            InventoryStockTransactionType.StockIn,
            20m,
            "RECEIPT-1",
            location);
        harness.AddTransaction(
            healthyItem,
            InventoryStockTransactionType.StockOut,
            4m,
            "ISS-202612-0001",
            location);
        harness.AddTransaction(
            healthyItem,
            InventoryStockTransactionType.Adjustment,
            2m,
            "ADJ-1",
            location,
            quantityBefore: 10m,
            quantityAfter: 8m);
        harness.AddTransaction(
            healthyItem,
            InventoryStockTransactionType.StockIn,
            5m,
            "OPENING-123456-abc",
            location);

        // Internal transfer must not count as received or issued.
        harness.AddTransaction(
            healthyItem,
            InventoryStockTransactionType.StockOut,
            3m,
            "TRANSFER-1",
            location);
        harness.AddTransaction(
            lowItem,
            InventoryStockTransactionType.StockIn,
            3m,
            "TRANSFER-1",
            otherLocation);

        var returnDocument = new RequisitionIssuanceReturn(
            "RTR-202612-0001",
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid());
        returnDocument.AddItem(new RequisitionIssuanceReturnItem(
            returnDocument.Id,
            Guid.NewGuid(),
            location.Id,
            1m));
        harness.Requisitions.RequisitionIssuanceReturns.Add(returnDocument);

        await harness.SaveInventoryAsync();
        await harness.Requisitions.SaveChangesAsync();

        var repository = harness.CreateRepository();
        var result = await repository.GetInventoryAsync(
            AnalyticsTestHarness.Scope());

        Assert.Equal(3, result.TotalRegisteredItems);
        Assert.Equal(13m, result.TotalAvailableQuantity);
        Assert.Equal(1, result.LowStockItems);
        Assert.Equal(1, result.OutOfStockItems);
        Assert.Equal(20m, result.StockReceivedQuantity);
        Assert.Equal(4m, result.StockIssuedQuantity);
        Assert.Equal(2m, result.StockAdjustedQuantity);
        Assert.Equal(1m, result.StockReturnedQuantity);
        Assert.Null(result.InventoryTurnover);

        var topItem = Assert.Single(result.TopIssuedItems);
        Assert.Equal(healthyItem.Id, topItem.InventoryItemId);
        Assert.Equal(4m, topItem.QuantityIssued);

        var movementPoint = Assert.Single(result.MovementTrend);
        Assert.Equal(20m, movementPoint.PrimaryQuantity);
        Assert.Equal(4m, movementPoint.SecondaryQuantity);

        Assert.Equal(2, result.CategoryDistribution.Count);
        Assert.Equal(
            1,
            result.CategoryDistribution.Single(
                category => category.CategoryId == categoryB.Id).ItemCount);

        var health = result.StockHealth.ToDictionary(row => row.Label);
        Assert.Equal(1, health["Healthy stock"].Count);
        Assert.Equal(1, health["Low stock"].Count);
        Assert.Equal(1, health["Out of stock"].Count);

        var warehouseRow = Assert.Single(result.WarehouseDistribution);
        Assert.Equal(13m, warehouseRow.QuantityOnHand);

        var unitRow = Assert.Single(result.QuantityByUnit);
        Assert.Equal(20m, unitRow.StockReceivedQuantity);
        Assert.Equal(4m, unitRow.StockIssuedQuantity);
    }

    [Fact]
    public async Task InventoryAnalytics_AppliesCategoryAndPeriodFilters()
    {
        await using var harness = AnalyticsTestHarness.Create();

        var categoryA = harness.CreateCategory("Office");
        var categoryB = harness.CreateCategory("Cleaning");
        var unit = harness.CreateUnit("PCS", "Piece");
        var warehouse = harness.CreateWarehouse("Main");
        var location = harness.CreateLocation(warehouse, "A-01");

        var itemA = harness.CreateItem(categoryA, unit, "Ballpen", 5m);
        var itemB = harness.CreateItem(categoryB, unit, "Soap", 2m);

        harness.SetBalance(itemA, 10m);
        harness.SetBalance(itemB, 10m);

        var now = DateTime.UtcNow;
        harness.AddTransaction(
            itemA,
            InventoryStockTransactionType.StockIn,
            5m,
            "REC-OLD",
            location,
            createdAtUtc: now.AddDays(-40));
        harness.AddTransaction(
            itemA,
            InventoryStockTransactionType.StockIn,
            7m,
            "REC-NEW",
            location,
            createdAtUtc: now.AddHours(-1));
        harness.AddTransaction(
            itemB,
            InventoryStockTransactionType.StockIn,
            9m,
            "REC-B",
            location,
            createdAtUtc: now.AddHours(-1));

        await harness.SaveInventoryAsync();

        var repository = harness.CreateRepository();
        var result = await repository.GetInventoryAsync(
            AnalyticsTestHarness.Scope(
                fromUtc: now.AddDays(-1),
                toUtc: now.AddDays(1),
                categoryId: categoryA.Id));

        Assert.Equal(1, result.TotalRegisteredItems);
        Assert.Equal(7m, result.StockReceivedQuantity);
        Assert.All(result.WarehouseDistribution, row =>
            Assert.Equal(warehouse.Id, row.WarehouseId));
    }
}
