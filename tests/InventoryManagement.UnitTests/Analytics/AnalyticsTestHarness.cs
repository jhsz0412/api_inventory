using Approvals.Infrastructure.Persistence;
using Delivery.Infrastructure.Persistence;
using Fulfillment.Infrastructure.Persistence;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;
using Planning.Infrastructure.Persistence;
using Reporting.Application.DTOs.Analytics;
using Reporting.Infrastructure.Persistence.Repositories;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.UnitTests.Analytics;

/// <summary>
/// Shared in-memory context harness for analytics repository and service
/// tests. Each instance uses isolated databases.
/// </summary>
public sealed class AnalyticsTestHarness : IAsyncDisposable
{
    private AnalyticsTestHarness()
    {
        var suffix = Guid.NewGuid().ToString("N");

        Inventory = new InventoryDbContext(
            new DbContextOptionsBuilder<InventoryDbContext>()
                .UseInMemoryDatabase($"analytics-inventory-{suffix}")
                .Options);
        Requisitions = new RequisitionsDbContext(
            new DbContextOptionsBuilder<RequisitionsDbContext>()
                .UseInMemoryDatabase($"analytics-requisitions-{suffix}")
                .Options);
        Delivery = new DeliveryDbContext(
            new DbContextOptionsBuilder<DeliveryDbContext>()
                .UseInMemoryDatabase($"analytics-delivery-{suffix}")
                .Options);
        Organization = new OrganizationDbContext(
            new DbContextOptionsBuilder<OrganizationDbContext>()
                .UseInMemoryDatabase($"analytics-organization-{suffix}")
                .Options);
        Fulfillment = new FulfillmentDbContext(
            new DbContextOptionsBuilder<FulfillmentDbContext>()
                .UseInMemoryDatabase($"analytics-fulfillment-{suffix}")
                .Options);
        Planning = new PlanningDbContext(
            new DbContextOptionsBuilder<PlanningDbContext>()
                .UseInMemoryDatabase($"analytics-planning-{suffix}")
                .Options);
        Approvals = new ApprovalsDbContext(
            new DbContextOptionsBuilder<ApprovalsDbContext>()
                .UseInMemoryDatabase($"analytics-approvals-{suffix}")
                .Options);
    }

    public InventoryDbContext Inventory { get; }

    public RequisitionsDbContext Requisitions { get; }

    public DeliveryDbContext Delivery { get; }

    public OrganizationDbContext Organization { get; }

    public FulfillmentDbContext Fulfillment { get; }

    public PlanningDbContext Planning { get; }

    public ApprovalsDbContext Approvals { get; }

    public static AnalyticsTestHarness Create() => new();

    public AnalyticsRepository CreateRepository()
    {
        return new AnalyticsRepository(
            Inventory,
            Requisitions,
            Delivery,
            Organization,
            Fulfillment,
            Planning,
            Approvals);
    }

    public static AnalyticsQueryScope Scope(
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        Guid? departmentId = null,
        Guid? fiscalYearId = null,
        Guid? categoryId = null,
        Guid? warehouseId = null,
        bool isGlobal = true,
        bool isProcessing = false,
        bool includeAllForOperations = true,
        string grouping = "daily")
    {
        var from = fromUtc ?? DateTime.UtcNow.AddDays(-1);
        var to = toUtc ?? DateTime.UtcNow.AddDays(1);

        return new AnalyticsQueryScope(
            isGlobal
                ? "Global"
                : isProcessing
                    ? "ProcessingDepartment"
                    : "RequestingDepartment",
            isGlobal,
            isProcessing,
            includeAllForOperations,
            departmentId,
            from,
            to,
            fiscalYearId,
            categoryId,
            warehouseId,
            grouping);
    }

    public InventoryCategory CreateCategory(string name)
    {
        var category = new InventoryCategory(
            name[..Math.Min(3, name.Length)].ToUpperInvariant() +
            Guid.NewGuid().ToString("N")[..4],
            name);
        Inventory.InventoryCategories.Add(category);
        return category;
    }

    public UnitOfMeasure CreateUnit(string code, string name)
    {
        var unit = new UnitOfMeasure(code, name);
        Inventory.UnitsOfMeasure.Add(unit);
        return unit;
    }

    public Warehouse CreateWarehouse(string name)
    {
        var warehouse = new Warehouse(
            "WH" + Guid.NewGuid().ToString("N")[..4],
            name);
        Inventory.Warehouses.Add(warehouse);
        return warehouse;
    }

    public StorageLocation CreateLocation(Warehouse warehouse, string code)
    {
        var location = new StorageLocation(warehouse.Id, code, code + " location");
        Inventory.StorageLocations.Add(location);
        return location;
    }

    public InventoryItem CreateItem(
        InventoryCategory category,
        UnitOfMeasure unit,
        string name,
        decimal reorderLevel = 0)
    {
        var item = new InventoryItem(
            "ITEM-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(),
            Random.Shared.Next(100000, 999999).ToString(),
            name,
            category.Id,
            unit.Id,
            reorderLevel: reorderLevel);
        Inventory.InventoryItems.Add(item);
        return item;
    }

    public InventoryStockBalance SetBalance(
        InventoryItem item,
        decimal quantity)
    {
        var balance = new InventoryStockBalance(item.Id);
        if (quantity > 0)
            balance.IncreaseStock(quantity);
        Inventory.InventoryStockBalances.Add(balance);
        return balance;
    }

    public InventoryLocationStockBalance SetLocationBalance(
        InventoryItem item,
        StorageLocation location,
        decimal quantity)
    {
        var balance = new InventoryLocationStockBalance(item.Id, location.Id);
        if (quantity > 0)
            balance.IncreaseStock(quantity);
        Inventory.InventoryLocationStockBalances.Add(balance);
        return balance;
    }

    public InventoryStockTransaction AddTransaction(
        InventoryItem item,
        InventoryStockTransactionType type,
        decimal quantity,
        string? referenceNumber,
        StorageLocation? location = null,
        DateTime? createdAtUtc = null,
        decimal? quantityBefore = null,
        decimal? quantityAfter = null)
    {
        var before = quantityBefore ??
            (type == InventoryStockTransactionType.StockOut ? quantity : 0m);
        var after = quantityAfter ??
            (type == InventoryStockTransactionType.StockIn
                ? before + quantity
                : Math.Max(0m, before - quantity));

        var transaction = new InventoryStockTransaction(
            item.Id,
            type,
            quantity,
            before,
            after,
            referenceNumber);

        if (location is not null)
            transaction.AssignStorageLocation(location.Id);

        Inventory.InventoryStockTransactions.Add(transaction);

        if (createdAtUtc.HasValue)
        {
            Inventory.Entry(transaction)
                .Property(existing => existing.CreatedAtUtc)
                .CurrentValue = createdAtUtc.Value;
        }

        return transaction;
    }

    public async Task SaveInventoryAsync() =>
        await Inventory.SaveChangesAsync();

    public async ValueTask DisposeAsync()
    {
        await Inventory.DisposeAsync();
        await Requisitions.DisposeAsync();
        await Delivery.DisposeAsync();
        await Organization.DisposeAsync();
        await Fulfillment.DisposeAsync();
        await Planning.DisposeAsync();
        await Approvals.DisposeAsync();
    }
}
