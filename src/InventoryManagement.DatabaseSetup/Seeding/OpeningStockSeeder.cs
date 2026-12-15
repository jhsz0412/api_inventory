
using Inventory.Application.DTOs;
using Inventory.Application.Services;
using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.DatabaseSetup.Seeding;

public static class OpeningStockSeeder
{
    // Every seeded item starts with this quantity at the primary storage
    // location so demonstrations and testing never begin out of stock.
    private const decimal TargetQuantity = 1000m;

    private const string WarehouseCode = "MAIN";
    private const string LocationCode = "A-01";

    // One deterministic reference per item keeps the seeded receipt traceable
    // and lets the seeder recognise stock it already received.
    private const string ReferencePrefix = "SEED-OPENING-";

    public static async Task SeedAsync(
        InventoryDbContext inventoryDb,
        IInventoryService inventoryService,
        CancellationToken cancellationToken = default)
    {
        var warehouse = await inventoryDb.Warehouses
            .SingleOrDefaultAsync(
                x => x.Code == WarehouseCode,
                cancellationToken)
            ?? throw new InvalidOperationException(
                $"Warehouse '{WarehouseCode}' was not found.");

        var location = await inventoryDb.StorageLocations
            .SingleOrDefaultAsync(
                x => x.WarehouseId == warehouse.Id &&
                     x.Code == LocationCode,
                cancellationToken)
            ?? throw new InvalidOperationException(
                $"Storage location '{LocationCode}' was not found.");

        if (!location.IsActive)
        {
            throw new InvalidOperationException(
                $"Storage location '{LocationCode}' is inactive. " +
                "No stock was received.");
        }

        var items = await inventoryDb.InventoryItems
            .OrderBy(x => x.ItemCode)
            .ToListAsync(cancellationToken);

        if (items.Count == 0)
        {
            throw new InvalidOperationException(
                "No inventory items were found. Run InventorySeeder first.");
        }

        // Receipts this seeder already created. Their presence means the item
        // was seeded before, so a re-run must not add stock again even if the
        // quantity has since been consumed by normal application use.
        var existingReferences = await inventoryDb.InventoryStockTransactions
            .Where(x => x.TransactionType ==
                            InventoryStockTransactionType.StockIn &&
                        x.ReferenceNumber != null &&
                        x.ReferenceNumber.StartsWith(ReferencePrefix))
            .Select(x => x.ReferenceNumber!)
            .ToListAsync(cancellationToken);

        var alreadySeeded = new HashSet<string>(
            existingReferences,
            StringComparer.OrdinalIgnoreCase);

        var itemIds = items.Select(x => x.Id).ToList();

        var quantitiesOnHand = await inventoryDb
            .InventoryLocationStockBalances
            .Where(x => x.StorageLocationId == location.Id &&
                        itemIds.Contains(x.InventoryItemId))
            .ToDictionaryAsync(
                x => x.InventoryItemId,
                x => x.QuantityOnHand,
                cancellationToken);

        var receivedItems = 0;
        var sufficientItems = 0;
        var skippedItems = 0;

        foreach (var item in items)
        {
            var reference = $"{ReferencePrefix}{item.ItemCode}";

            if (alreadySeeded.Contains(reference))
            {
                skippedItems++;
                continue;
            }

            var onHand = quantitiesOnHand.TryGetValue(item.Id, out var quantity)
                ? quantity
                : 0m;

            var shortfall = TargetQuantity - onHand;

            if (shortfall <= 0m)
            {
                sufficientItems++;
                continue;
            }

            await inventoryService.ReceiveStockAtLocationAsync(
                new ReceiveStockAtLocationRequest(
                    InventoryItemId: item.Id,
                    StorageLocationId: location.Id,
                    Quantity: shortfall,
                    ReferenceNumber: reference,
                    Remarks: "Default opening stock seeded by DatabaseSetup."),
                cancellationToken);

            receivedItems++;
        }

        Console.WriteLine(
            $"Opening stock ready at {WarehouseCode}/{LocationCode} " +
            $"(target {TargetQuantity} per item). " +
            $"Received: {receivedItems}, " +
            $"Already at target: {sufficientItems}, " +
            $"Previously seeded: {skippedItems}, " +
            $"Total items: {items.Count}.");
    }
}
