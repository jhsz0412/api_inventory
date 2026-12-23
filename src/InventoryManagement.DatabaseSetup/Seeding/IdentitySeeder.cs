using BuildingBlocks.Application.Security;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;
using System.Globalization;

namespace InventoryManagement.DatabaseSetup.Seeding;

public static class IdentitySeeder
{
    internal const string AdminUserName = "Administrator";
    private const string AdminEmail = "administrator@inventory.local";
    private const string AdminRoleName = "System Administrator";

    private static readonly string[] PermissionCodes =
    [
        // Approvals
        "approvals.inbox.read",
        "approvals.workflows.manage",
        "approvals.workflows.read",

        // Cross-cutting
        AccessPermissions.DataGlobalRead,

        // Delivery
        "deliver.cancel",
        "deliveries.create",
        "deliveries.dispatch",
        "deliveries.read",
        "deliveries.recover",
        "deliveries.update",

        // Fulfillment
        "fulfillment.accept",
        "fulfillment.issue",
        "fulfillment.prepare",
        "fulfillment.read",
        "fulfillment.receive",
        "fulfillment.verify",

        // Organization - Departments
        "departments.create",
        "departments.processing.manage",
        "departments.read",
        "departments.update",

        // Organization - Employees
        "employees.manage",
        "employees.read",

        // Organization - Groups
        "groups.manage",
        "groups.read",

        // Identity
        "identity.permissions.manage",
        "identity.roles.manage",
        "identity.users.manage",
        "identity.users.roles.manage",

        // Inventory - Categories
        "inventory.categories.create",
        "inventory.categories.delete",
        "inventory.categories.read",
        "inventory.categories.update",

        // Inventory - Items
        "inventory.items.create",
        "inventory.items.delete",
        "inventory.items.delete-permanent",
        "inventory.items.read",
        "inventory.items.restore",
        "inventory.items.update",

        // Inventory - Stock
        "inventory.stock.adjust",
        "inventory.stock.issue",
        "inventory.stock.read",
        "inventory.stock.receive",
        "inventory.stock-card.read",

        // Inventory - Storage Locations
        "inventory.storage-locations.create",
        "inventory.storage-locations.delete",
        "inventory.storage-locations.manage",
        "inventory.storage-locations.read",
        "inventory.storage-locations.update",

        // Inventory - Units
        "inventory.units.create",
        "inventory.units.delete",
        "inventory.units.read",
        "inventory.units.update",

        // Inventory - Warehouses
        "inventory.warehouses.create",
        "inventory.warehouses.delete",
        "inventory.warehouses.read",
        "inventory.warehouses.update",

        // Navigation
        "navigation.menus.create",
        "navigation.menus.delete",
        "navigation.menus.read",
        "navigation.menus.update",

        // Planning - Fiscal Years
        "planning.fiscal-years.create",
        "planning.fiscal-years.delete",
        "planning.fiscal-years.read",
        "planning.fiscal-years.update",

        // Planning - PPMP
        "planning.ppmp.approve",
        "planning.ppmp.create",
        "planning.ppmp.read",
        "planning.ppmp.reject",
        "planning.ppmp.return",
        "planning.ppmp.submit",
        "planning.ppmp.update",
        "planning.ppmp.utilization.read",

        // Organization - Positions
        "positions.manage",
        "positions.read",

        // Reporting
        "reports.rsmi.read",

        // System
        "system.dashboard.read",

        // Requisitions
        "requisitions.approve",
        "requisitions.cancel",
        "requisitions.corrections.create",
        "requisitions.corrections.read",
        "requisitions.create",
        "requisitions.fulfill",
        "requisitions.issuances.read",
        "requisitions.issue",
        "requisitions.read",
        "requisitions.reject",
        "requisitions.returns.create",
        "requisitions.returns.read",
        "requisitions.submit",
        "requisitions.update"
    ];

    public static async Task SeedAsync(
        IdentityDbContext identityDb,
        OrganizationDbContext organizationDb,
        string adminPassword,
        CancellationToken cancellationToken = default)
    {
        // 1. Find the System Administrator employee.
        var employee = await organizationDb.Employees
            .SingleOrDefaultAsync(
                x => x.EmployeeNumber == "ADMIN-001",
                cancellationToken);

        if (employee is null)
        {
            throw new InvalidOperationException(
                "Employee ADMIN-001 was not found. " +
                "Run OrganizationSeeder before IdentitySeeder.");
        }

        // 2. Create or reuse all seeded permissions.
        var existingPermissions = await identityDb.Permissions
            .ToDictionaryAsync(
                x => x.Code,
                cancellationToken);

        foreach (var code in PermissionCodes)
        {
            if (existingPermissions.ContainsKey(code))
            {
                continue;
            }

            var name = CultureInfo.InvariantCulture.TextInfo
                .ToTitleCase(
                    code.Replace('.', ' ').Replace('-', ' '));

            var permission = new Permission
            {
                Code = code,
                Name = name,
                Description = $"Allows the user to perform: {name}."
            };

            identityDb.Permissions.Add(permission);
            existingPermissions.Add(code, permission);
        }

        await identityDb.SaveChangesAsync(cancellationToken);

        // 3. Create or reuse the System Administrator role.
        var role = await identityDb.Roles
            .SingleOrDefaultAsync(
                x => x.Name == AdminRoleName,
                cancellationToken);

        if (role is null)
        {
            role = new Role
            {
                Name = AdminRoleName,
                Description = "Full access to Inventory Management."
            };

            identityDb.Roles.Add(role);
            await identityDb.SaveChangesAsync(cancellationToken);
        }

        // 4. Assign every seeded permission to the System Administrator role.
        var assignedPermissionIds = await identityDb.RolePermissions
            .Where(x => x.RoleId == role.Id)
            .Select(x => x.PermissionId)
            .ToListAsync(cancellationToken);

        var assignedSet = assignedPermissionIds.ToHashSet();

        foreach (var permission in existingPermissions.Values)
        {
            if (assignedSet.Add(permission.Id))
            {
                identityDb.RolePermissions.Add(new RolePermission
                {
                    RoleId = role.Id,
                    PermissionId = permission.Id
                });
            }
        }

        await identityDb.SaveChangesAsync(cancellationToken);

        // 5. Create or reuse the System Administrator account.
        var user = await identityDb.Users
            .SingleOrDefaultAsync(
                x => x.UserName == AdminUserName,
                cancellationToken);

        if (user is null)
        {
            var emailInUse = await identityDb.Users
                .AnyAsync(
                    x => x.Email == AdminEmail,
                    cancellationToken);

            if (emailInUse)
            {
                throw new InvalidOperationException(
                    $"The email {AdminEmail} is already used by another account.");
            }

            if (string.IsNullOrWhiteSpace(adminPassword))
            {
                throw new InvalidOperationException(
                    "The Administrator password is required.");
            }

            if (adminPassword.Length < 12)
            {
                throw new InvalidOperationException(
                    "The Administrator password must be at least 12 characters.");
            }

            user = new User
            {
                EmployeeId = employee.Id,
                UserName = AdminUserName,
                Email = AdminEmail,
                PasswordHash = new PasswordHashingService()
                    .HashPassword(adminPassword),
                IsActive = true
            };

            identityDb.Users.Add(user);
            await identityDb.SaveChangesAsync(cancellationToken);
        }
        else if (user.EmployeeId != employee.Id)
        {
            throw new InvalidOperationException(
                "The existing Administrator account is linked to a different " +
                "employee. No account changes were made.");
        }

        // 6. Assign the System Administrator role to the Administrator account.
        var adminRoleAssigned = await identityDb.UserRoles
            .AnyAsync(
                x => x.UserId == user.Id && x.RoleId == role.Id,
                cancellationToken);

        if (!adminRoleAssigned)
        {
            identityDb.UserRoles.Add(new UserRole
            {
                UserId = user.Id,
                RoleId = role.Id
            });

            await identityDb.SaveChangesAsync(cancellationToken);
        }

        Console.WriteLine(
            $"Identity defaults ready. User: {user.UserName}; Role: {role.Name}");
    }
}
