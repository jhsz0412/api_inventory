using Inventory.Domain.Entities;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.DatabaseSetup.Seeding;

public static class InventorySeeder
{
    private static readonly (string Code, string Name)[] Categories =
    [
        ("SCHOOL", "School Supplies"),
        ("MEDICAL", "Medical Supplies"),
        ("OFFICE", "Office Supplies"),
        ("CLEANING", "Cleaning Supplies"),
        ("FOOD", "Food Supplies"),
        ("ELECTRICAL", "Electrical Supplies"),
        ("LABORATORY", "Laboratory Supplies"),
        ("CONSTRUCTION", "Construction Supplies"),
        ("STATIONERY", "Stationery"),
        ("FURNITURE", "Furniture"),
        ("IT", "IT Supplies"),
        ("TOOLS", "Tools and Equipment"),
        ("SAFETY", "Safety Supplies"),
        ("PPE", "Personal Protective Equipment"),
        ("OFFICE-FURN", "Office Furniture"),
        ("PETTY-CASH", "Petty Cash"),
        ("MAINTENANCE", "Maintenance Supplies"),
        ("HYGIENE", "Hygiene Products"),
        ("PACKAGING", "Packaging Materials"),
        ("SPORTS", "Sports Equipment"),
        ("FIRST-AID", "First Aid Supplies"),
        ("WASTE", "Waste Management Supplies")
    ];

    private static readonly (string Code, string Name)[] Units =
    [
        ("PCS", "Pieces"),
        ("ROLL", "Roll"),
        ("PACK", "Pack"),
        ("PAIR", "Pair"),
        ("SET", "Set"),
        ("BOX", "Box"),
        ("BOTTLE", "Bottle"),
        ("LITER", "Liter"),
        ("ML", "Milliliter"),
        ("KILOGRAM", "Kilogram"),
        ("GRAM", "Gram"),
        ("METER", "Meter"),
        ("CENTIMETER", "Centimeter"),
        ("INCH", "Inch"),
        ("FOOT", "Foot"),
        ("YARD", "Yard"),
        ("GALLON", "Gallon"),
        ("QUART", "Quart"),
        ("PINT", "Pint"),
        ("DOZEN", "Dozen"),
        ("CASE", "Case"),
        ("CRATE", "Crate"),
        ("SHEET", "Sheet"),
        ("BUNDLE", "Bundle"),
        ("SACK", "Sack"),
        ("CAN", "Can"),
        ("TUBE", "Tube"),
        ("BAR", "Bar"),
        ("TABLET", "Tablet"),
        ("STRIP", "Strip")
    ];

    private static readonly (string Code, string Name, string Description)[] Warehouses =
    [
        ("MAIN", "Main Warehouse", "Primary inventory storage facility."),
        ("NORTH", "North Warehouse", "Northern regional storage facility."),
        ("SOUTH", "South Warehouse", "Southern regional storage facility."),
        ("EAST", "East Warehouse", "Eastern regional storage facility."),
        ("WEST", "West Warehouse", "Western regional storage facility.")
    ];

    private static readonly (string WarehouseCode, string Code, string Name, string Description)[]
        StorageLocations =
    [
        ("MAIN", "A-01", "A-01", "Primary storage location."),
        ("MAIN", "A-02", "A-02", "Secondary storage location."),
        ("NORTH", "B-01", "B-01", "Primary storage location."),
        ("NORTH", "B-02", "B-02", "Secondary storage location."),
        ("SOUTH", "C-01", "C-01", "Primary storage location."),
        ("SOUTH", "C-02", "C-02", "Secondary storage location."),
        ("EAST", "D-01", "D-01", "Primary storage location."),
        ("EAST", "D-02", "D-02", "Secondary storage location."),
        ("WEST", "E-01", "E-01", "Primary storage location."),
        ("WEST", "E-02", "E-02", "Secondary storage location.")
    ];

    private const int ItemsPerUnit = 5;
    private const decimal DefaultReorderLevel = 10m;

    public static async Task SeedAsync(
        InventoryDbContext inventoryDb,
        CancellationToken cancellationToken = default)
    {
        // 1. Create or reuse every inventory category.
        var categoriesByCode = await inventoryDb.InventoryCategories
            .ToDictionaryAsync(x => x.Code, cancellationToken);
        var categories = new List<InventoryCategory>();

        foreach (var (code, name) in Categories)
        {
            if (!categoriesByCode.TryGetValue(code, out var category))
            {
                category = new InventoryCategory(
                    code,
                    name,
                    $"{name} category.");

                inventoryDb.InventoryCategories.Add(category);
                categoriesByCode.Add(code, category);
            }

            categories.Add(category);
        }

        await inventoryDb.SaveChangesAsync(cancellationToken);

        // 2. Create or reuse every unit of measure.
        var unitsByCode = await inventoryDb.UnitsOfMeasure
            .ToDictionaryAsync(x => x.Code, cancellationToken);
        var units = new List<UnitOfMeasure>();

        foreach (var (code, name) in Units)
        {
            if (!unitsByCode.TryGetValue(code, out var unit))
            {
                unit = new UnitOfMeasure(code, name);

                inventoryDb.UnitsOfMeasure.Add(unit);
                unitsByCode.Add(code, unit);
            }

            units.Add(unit);
        }

        await inventoryDb.SaveChangesAsync(cancellationToken);

        // 3. Create or reuse every warehouse.
        var warehousesByCode = await inventoryDb.Warehouses
            .ToDictionaryAsync(x => x.Code, cancellationToken);

        foreach (var (code, name, description) in Warehouses)
        {
            if (warehousesByCode.ContainsKey(code))
            {
                continue;
            }

            var warehouse = new Warehouse(code, name, description);

            inventoryDb.Warehouses.Add(warehouse);
            warehousesByCode.Add(code, warehouse);
        }

        await inventoryDb.SaveChangesAsync(cancellationToken);

        // 4. Create or reuse storage locations for each warehouse.
        foreach (var (warehouseCode, code, name, description) in StorageLocations)
        {
            if (!warehousesByCode.TryGetValue(warehouseCode, out var warehouse))
            {
                throw new InvalidOperationException(
                    $"Warehouse '{warehouseCode}' was not seeded.");
            }

            var exists = await inventoryDb.StorageLocations
                .AnyAsync(
                    x => x.WarehouseId == warehouse.Id && x.Code == code,
                    cancellationToken);

            if (exists)
            {
                continue;
            }

            inventoryDb.StorageLocations.Add(
                new StorageLocation(
                    warehouse.Id,
                    code,
                    name,
                    description));
        }

        await inventoryDb.SaveChangesAsync(cancellationToken);

        // 5. Ensure the single-row stock-number sequence exists.
        var sequence = await inventoryDb.InventoryItemNumberSequences
            .SingleOrDefaultAsync(
                x => x.Id == InventoryItemNumberSequence.SingletonId,
                cancellationToken);

        if (sequence is null)
        {
            sequence = new InventoryItemNumberSequence(
                InventoryItemNumberSequence.SingletonId);

            inventoryDb.InventoryItemNumberSequences.Add(sequence);
        }

        // 6. Create five items for every unit of measure.
        var existingItemCodes = await inventoryDb.InventoryItems
            .Select(x => x.ItemCode)
            .ToHashSetAsync(cancellationToken);

        for (var unitIndex = 0; unitIndex < units.Count; unitIndex++)
        {
            var unit = units[unitIndex];

            for (var number = 1; number <= ItemsPerUnit; number++)
            {
                var itemCode = $"{unit.Code}-{number:D3}";

                if (existingItemCodes.Contains(itemCode))
                {
                    continue;
                }

                var category = categories[
                    (unitIndex * ItemsPerUnit + (number - 1)) %
                    categories.Count];

                var item = new InventoryItem(
                    itemCode: itemCode,
                    stockNumber: sequence.GetNextStockNumber(),
                    name: $"{unit.Name} Item {number}",
                    categoryId: category.Id,
                    unitOfMeasureId: unit.Id,
                    description: $"Seeded sample item measured in {unit.Name}.",
                    reorderLevel: DefaultReorderLevel);

                inventoryDb.InventoryItems.Add(item);
                existingItemCodes.Add(itemCode);
            }
        }

        await inventoryDb.SaveChangesAsync(cancellationToken);

        Console.WriteLine(
            "Inventory defaults ready: " +
            $"{categories.Count} categories, {units.Count} units, " +
            $"{warehousesByCode.Count} warehouses, " +
            $"{StorageLocations.Length} storage locations, " +
            $"{units.Count * ItemsPerUnit} items.");
    }
}
