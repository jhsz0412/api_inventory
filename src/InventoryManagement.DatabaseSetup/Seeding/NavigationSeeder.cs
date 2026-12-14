
using Microsoft.EntityFrameworkCore;
using Navigation.Domain.Entities;
using Navigation.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence;

namespace InventoryManagement.DatabaseSetup.Seeding;

public static class NavigationSeeder
{
    public static async Task SeedAsync(
        NavigationDbContext navigationDb,
        OrganizationDbContext organizationDb,
        CancellationToken cancellationToken = default)
    {
        // 1. Find the active System Administrators group.
        var adminGroup = await organizationDb.Groups
            .SingleOrDefaultAsync(
                group => group.Code == "SYSADMIN" && group.IsActive,
                cancellationToken);

        if (adminGroup is null)
        {
            throw new InvalidOperationException(
                "The active SYSADMIN group was not found. " +
                "Run OrganizationSeeder first.");
        }

        // 2. Verify that ADMIN-001 belongs to the SYSADMIN group.
        var adminEmployee = await organizationDb.Employees
            .SingleOrDefaultAsync(
                employee => employee.EmployeeNumber == "ADMIN-001",
                cancellationToken);

        if (adminEmployee is null)
        {
            throw new InvalidOperationException(
                "System Administrator employee ADMIN-001 was not found. " +
                "Run OrganizationSeeder first.");
        }

        var isAdminMember = await organizationDb.GroupMembers
            .AnyAsync(
                membership =>
                    membership.GroupId == adminGroup.Id &&
                    membership.EmployeeId == adminEmployee.Id,
                cancellationToken);

        if (!isAdminMember)
        {
            throw new InvalidOperationException(
                "ADMIN-001 is not a member of the SYSADMIN group. " +
                "Run OrganizationSeeder first.");
        }

        // 3. Create or reuse the Inventory parent menu.
        var inventory = await navigationDb.MenuItems
            .SingleOrDefaultAsync(
                menu => menu.Name == "Inventory",
                cancellationToken);

        if (inventory is null)
        {
            inventory = new MenuItem(
                name: "Inventory",
                label: "Inventory",
                route: null,
                icon: "boxes",
                parentMenuItemId: null,
                sortOrder: 1);

            navigationDb.MenuItems.Add(inventory);
        }

        // Keep track of the parent and child menu IDs.
        var menuItemIds = new List<Guid>
        {
            inventory.Id
        };

        // 4. Define the default Inventory child menus.
        var children = new[]
        {
            new
            {
                Name = "InventoryItems",
                Label = "Items",
                Route = "/inventory/items",
                Icon = "package",
                SortOrder = 1
            },
            new
            {
                Name = "InventoryCategories",
                Label = "Categories",
                Route = "/inventory/categories",
                Icon = "tags",
                SortOrder = 2
            },
            new
            {
                Name = "UnitsOfMeasurement",
                Label = "Units of Measurement",
                Route = "/inventory/units-of-measure",
                Icon = "ruler",
                SortOrder = 3
            },
            new
            {
                Name = "Warehouses",
                Label = "Warehouses",
                Route = "/inventory/warehouses",
                Icon = "warehouse",
                SortOrder = 4
            },
            new
            {
                Name = "StorageLocations",
                Label = "Storage Locations",
                Route = "/inventory/storage-locations",
                Icon = "map-pin",
                SortOrder = 5
            },
            new
            {
                Name = "InventoryStock",
                Label = "Stock",
                Route = "/inventory/stock",
                Icon = "boxes",
                SortOrder = 6
            },
            new
            {
                Name = "StockMovements",
                Label = "Stock Movements",
                Route = "/inventory/stock-movements",
                Icon = "arrow-left-right",
                SortOrder = 7
            }
        };

        // 5. Create or reuse each child menu.
        foreach (var definition in children)
        {
            var existing = await navigationDb.MenuItems
                .SingleOrDefaultAsync(
                    menu => menu.Name == definition.Name,
                    cancellationToken);

            if (existing is not null)
            {
                menuItemIds.Add(existing.Id);
                continue;
            }

            var child = new MenuItem(
                name: definition.Name,
                label: definition.Label,
                route: definition.Route,
                icon: definition.Icon,
                parentMenuItemId: inventory.Id,
                sortOrder: definition.SortOrder);

            navigationDb.MenuItems.Add(child);
            menuItemIds.Add(child.Id);
        }

        // Persist menu items before creating their group assignments.
        await navigationDb.SaveChangesAsync(cancellationToken);

        // 6. Find existing assignments to avoid duplicates.
        var existingAssignments = await navigationDb.GroupMenuItems
            .Where(assignment =>
                assignment.GroupId == adminGroup.Id &&
                menuItemIds.Contains(assignment.MenuItemId))
            .Select(assignment => assignment.MenuItemId)
            .ToHashSetAsync(cancellationToken);

        // 7. Assign all default Inventory menus to SYSADMIN.
        var newAssignmentsCount = 0;

        foreach (var menuItemId in menuItemIds)
        {
            if (existingAssignments.Contains(menuItemId))
            {
                continue;
            }

            navigationDb.GroupMenuItems.Add(
                new GroupMenuItem(
                    adminGroup.Id,
                    menuItemId));

            newAssignmentsCount++;
        }

        await navigationDb.SaveChangesAsync(cancellationToken);

        Console.WriteLine(
            "Navigation defaults ready: Inventory and its seven child menus.");

        Console.WriteLine(
            $"Group menu assignments ready. Group: {adminGroup.Code}; " +
            $"New assignments: {newAssignmentsCount}.");
    }
}
