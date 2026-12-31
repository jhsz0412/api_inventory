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

        // 3. Load every existing menu so the seed is idempotent.
        var menusByName = await navigationDb.MenuItems
            .ToDictionaryAsync(x => x.Name, cancellationToken);

        MenuItem EnsureMenu(
            string name,
            string label,
            string? route,
            string? icon,
            string? parentName,
            int sortOrder)
        {
            Guid? parentId = null;

            if (parentName is not null)
            {
                if (!menusByName.TryGetValue(parentName, out var parent))
                {
                    throw new InvalidOperationException(
                        $"Parent menu '{parentName}' was not seeded " +
                        $"before '{name}'.");
                }

                parentId = parent.Id;
            }

            if (menusByName.TryGetValue(name, out var existing))
            {
                // The default structure is authoritative, so existing rows
                // are corrected when labels, routes, icons, parents or sort
                // orders have drifted.
                if (existing.Label != label ||
                    existing.Route != NormalizeOptionalValue(route) ||
                    existing.Icon != NormalizeOptionalValue(icon) ||
                    existing.ParentMenuItemId != parentId ||
                    existing.SortOrder != sortOrder)
                {
                    existing.Update(
                        name,
                        label,
                        route,
                        icon,
                        parentId,
                        sortOrder);
                }

                return existing;
            }

            var menu = new MenuItem(
                name,
                label,
                route,
                icon,
                parentId,
                sortOrder);

            navigationDb.MenuItems.Add(menu);
            menusByName.Add(name, menu);

            return menu;
        }

        // 4. Seed the requested navigation structure.
        // Parents are ensured before their children so the parent id is
        // always available.
        EnsureMenu(
            "Dashboard", "Dashboard",
            "/dashboard", "gauge", null, 0);

        EnsureMenu(
            "GeneralSettings", "General Settings",
            null, "settings", null, 2);

        EnsureMenu(
            "SystemDashboard", "System Dashboard",
            "/system-dashboard", "activity", "GeneralSettings", 6);

        EnsureMenu(
            "Roles", "Roles",
            "/organization/roles", "shield-check", "GeneralSettings", 1);

        EnsureMenu(
            "Permission", "Permission",
            "/organization/permissions", "lock-keyhole", "GeneralSettings", 2);

        EnsureMenu(
            "MenuGroup", "Menu Groups",
            "/settings/group-menu-access", "settings", "GeneralSettings", 3);

        EnsureMenu(
            "MenuItems", "Menu Items",
            "/settings/menu-items", "list-tree", "GeneralSettings", 4);

        EnsureMenu(
            "GroupAccess", "Group Access",
            "/settings/menu-groups", "folder-key", "GeneralSettings", 5);

        EnsureMenu(
            "Planning", "Planning",
            null, "calendar-cog", null, 10);

        EnsureMenu(
            "Fiscal Years", "Fiscal Years",
            "/planning/fiscal-years", "calendar-sync", "Planning", 0);

        EnsureMenu(
            "PPMP", "PPMP",
            "/planning/ppmps", "lucide-square-chart-gantt", "Planning", 10);

        EnsureMenu(
            "Requisitions", "Requisitions",
            null, "notepad-text-icon", null, 15);

        EnsureMenu(
            "RequisitionOverview", "Requisition Overview",
            "/requisitions/overview", "layout-dashboard", "Requisitions", 0);

        EnsureMenu(
            "Requisition List", "Department Requisitions",
            "/requisitions", "clipboard-pen-line", "Requisitions", 10);

        EnsureMenu(
            "RequisitionTracking", "Requisition Tracking",
            "/requisitions/tracking", "route", "Requisitions", 20);

        EnsureMenu(
            "RequisitionHistory", "Requisition History & Audit",
            "/requisitions/history", "history", "Requisitions", 30);

        EnsureMenu(
            "Inventory", "Inventory",
            null, "boxes", null, 20);

        EnsureMenu(
            "InventoryItems", "Items",
            "/inventory/items", "package", "Inventory", 1);

        EnsureMenu(
            "InventoryCategories", "Categories",
            "/inventory/categories", "tags", "Inventory", 2);

        EnsureMenu(
            "UnitsOfMeasurement", "Units of Measurement",
            "/inventory/units-of-measure", "ruler", "Inventory", 3);

        EnsureMenu(
            "Warehouses", "Warehouses",
            "/inventory/warehouses", "warehouse", "Inventory", 4);

        EnsureMenu(
            "StorageLocations", "Storage Locations",
            "/inventory/storage-locations", "map-pin", "Inventory", 5);

        EnsureMenu(
            "InventoryStock", "Stock",
            "/inventory/stock", "boxes", "Inventory", 6);

        EnsureMenu(
            "StockMovements", "Stock Movements",
            "/inventory/stock-movements", "arrow-left-right", "Inventory", 7);

        EnsureMenu(
            "Organization", "Organization",
            null, "building", null, 30);

        EnsureMenu(
            "Employee", "Employee",
            "/organization/employees", "users2-icon", "Organization", 0);

        EnsureMenu(
            "Groups", "Groups",
            "/organization/groups", "user-group", "Organization", 1);

        EnsureMenu(
            "Departments", "Departments",
            "/organization/departments", "building-icon", "Organization", 20);

        EnsureMenu(
            "Positions", "Positions",
            "/organization/positions", "briefcase-business", "Organization", 30);

        // Fulfillment keeps its existing parent menu name and icon.
        EnsureMenu(
            "Fulfillment", "Fulfillment",
            null, "clipboard-check", null, 5);

        EnsureMenu(
            "FulfillmentQueue", "Fulfillment Queue",
            "/fulfillment", "list-checks", "Fulfillment", 1);

        EnsureMenu(
            "FulfillmentProcessing", "Fulfillment Processing",
            "/fulfillment/processing", "package-check", "Fulfillment", 2);

        EnsureMenu(
            "DeliveryDispatch", "Delivery Dispatch",
            "/fulfillment/dispatch", "truck", "Fulfillment", 3);

        EnsureMenu(
            "ReceivingExceptions", "Receiving & Exceptions",
            "/fulfillment/receiving", "package-open", "Fulfillment", 4);

        EnsureMenu(
            "Approvals", "Approvals",
            null, "lucide-users-round-collaboration", null, 50);

        EnsureMenu(
            "Inbox", "Inbox",
            "/approvals/inbox", "inbox", "Approvals", 0);

        EnsureMenu(
            "Workflows", "Workflows",
            "/approvals/workflows", "lucide-workflow", "Approvals", 10);

        await navigationDb.SaveChangesAsync(cancellationToken);

        // 5. Assign every menu item to the SYSADMIN group.
        var allMenuIds = menusByName.Values
            .Select(menu => menu.Id)
            .ToList();

        var assignedMenuIds = await navigationDb.GroupMenuItems
            .Where(assignment => assignment.GroupId == adminGroup.Id)
            .Select(assignment => assignment.MenuItemId)
            .ToHashSetAsync(cancellationToken);

        var newAssignmentsCount = 0;

        foreach (var menuId in allMenuIds)
        {
            if (assignedMenuIds.Contains(menuId))
            {
                continue;
            }

            navigationDb.GroupMenuItems.Add(
                new GroupMenuItem(
                    adminGroup.Id,
                    menuId));

            assignedMenuIds.Add(menuId);
            newAssignmentsCount++;
        }

        await navigationDb.SaveChangesAsync(cancellationToken);

        Console.WriteLine(
            $"Navigation defaults ready: {allMenuIds.Count} menu items.");

        Console.WriteLine(
            $"Group menu assignments ready. Group: {adminGroup.Code}; " +
            $"New assignments: {newAssignmentsCount}.");
    }

    private static string? NormalizeOptionalValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
