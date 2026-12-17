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
        ("MAIN", "Main Warehouse", "Primary inventory storage facility.")
    ];

    private static readonly (string WarehouseCode, string Code, string Name, string Description)[]
        StorageLocations =
    [
        ("MAIN", "A-01", "A-01", "Primary storage location."),
        ("MAIN", "A-02", "A-02", "Secondary storage location.")
    ];

    // Curated sample items: (itemCode, name, categoryCode, unitCode).
    private static readonly (string ItemCode, string Name, string CategoryCode, string UnitCode)[] Items =
    [
        ("ITEM-001", "Notebook", "OFFICE", "PCS"),
        ("ITEM-002", "Ballpen", "OFFICE", "PCS"),
        ("ITEM-003", "Pencil", "SCHOOL", "PCS"),
        ("ITEM-004", "Eraser", "OFFICE", "PCS"),
        ("ITEM-005", "Ruler", "OFFICE", "PCS"),
        ("ITEM-006", "USB Flash Drive", "IT", "BOX"),
        ("ITEM-007", "Wireless Mouse", "IT", "BOX"),
        ("ITEM-008", "Keyboard", "IT", "BOX"),
        ("ITEM-009", "Headphones", "IT", "BOX"),
        ("ITEM-010", "Webcam", "IT", "BOX"),
        ("ITEM-011", "Stapler", "OFFICE", "PCS"),
        ("ITEM-012", "Paper Clips", "OFFICE", "BOX"),
        ("ITEM-013", "Whiteboard Marker", "OFFICE", "PACK"),
        ("ITEM-014", "Sticky Notes", "OFFICE", "PACK"),
        ("ITEM-015", "Scissors", "OFFICE", "PAIR"),
        ("ITEM-016", "Office Chair", "OFFICE-FURN", "SET"),
        ("ITEM-017", "Office Desk", "OFFICE-FURN", "BOX"),
        ("ITEM-018", "Bookshelf", "FURNITURE", "BOX"),
        ("ITEM-019", "Filing Cabinet", "OFFICE-FURN", "BOX"),
        ("ITEM-020", "Conference Table", "FURNITURE", "BOX"),
        ("ITEM-021", "Envelope", "OFFICE", "BOX"),
        ("ITEM-022", "Highlighter", "OFFICE", "BOX"),
        ("ITEM-023", "Correction Fluid", "OFFICE", "BOX"),
        ("ITEM-024", "Clear Tape", "OFFICE", "ROLL"),
        ("ITEM-025", "Calculator", "ELECTRICAL", "BOX"),
        ("ITEM-026", "Briefcase", "OFFICE", "BOX"),
        ("ITEM-027", "Notepad", "OFFICE", "PCS"),
        ("ITEM-028", "Folder", "OFFICE", "BOX"),
        ("ITEM-029", "Ring Binder", "OFFICE", "BOX"),
        ("ITEM-030", "Bulletin Board", "OFFICE", "BOX")
    ];

    private const decimal DefaultReorderLevel = 500m;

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

        // 6. Create the curated sample items.
        var existingItemCodes = await inventoryDb.InventoryItems
            .Select(x => x.ItemCode)
            .ToHashSetAsync(cancellationToken);

        foreach (var (itemCode, name, categoryCode, unitCode) in Items)
        {
            if (existingItemCodes.Contains(itemCode))
            {
                continue;
            }

            if (!categoriesByCode.TryGetValue(categoryCode, out var category) ||
                !unitsByCode.TryGetValue(unitCode, out var unit))
            {
                throw new InvalidOperationException(
                    $"Seeded item '{name}' has unknown category '{categoryCode}' " +
                    $"or unit '{unitCode}'.");
            }

            var item = new InventoryItem(
                itemCode: itemCode,
                stockNumber: sequence.GetNextStockNumber(),
                name: name,
                categoryId: category.Id,
                unitOfMeasureId: unit.Id,
                reorderLevel: DefaultReorderLevel);

            inventoryDb.InventoryItems.Add(item);
            existingItemCodes.Add(itemCode);
        }

        await inventoryDb.SaveChangesAsync(cancellationToken);

        Console.WriteLine(
            "Inventory defaults ready: " +
            $"{categories.Count} categories, {units.Count} units, " +
            $"{warehousesByCode.Count} warehouses, " +
            $"{StorageLocations.Length} storage locations, " +
            $"{Items.Length} items.");
    }
}
