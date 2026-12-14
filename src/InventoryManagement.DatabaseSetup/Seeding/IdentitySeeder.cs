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
        AccessPermissions.DataGlobalRead,

        // Identity Management
        "identity.users.manage",
        "identity.roles.manage",
        "identity.users.roles.manage",
        "identity.permissions.manage",

        // Organization Management
        "departments.read",
        "departments.create",
        "departments.update",

        "groups.read",
        "groups.manage",

        "positions.read",
        "positions.manage",

        "employees.read",
        "employees.manage",

        // Navigation Management
        "navigation.menus.read",
        "navigation.menus.create",
        "navigation.menus.update",
        "navigation.menus.delete",

        // Planning - Fiscal Years
        "planning.fiscal-years.read",
        "planning.fiscal-years.create",
        "planning.fiscal-years.update",
        "planning.fiscal-years.delete",

        // Planning - PPMP
        "planning.ppmp.read",
        "planning.ppmp.create",
        "planning.ppmp.update",
        "planning.ppmp.submit",
        "planning.ppmp.approve",
        "planning.ppmp.return",
        "planning.ppmp.reject",
        "planning.ppmp.utilization.read",

        // Requisitions
        "requisitions.create",
        "requisitions.read",
        "requisitions.update",
        "requisitions.submit",
        "requisitions.approve",
        "requisitions.reject",
        "requisitions.cancel",
        "requisitions.fulfill",
        "requisitions.issue",
        "requisitions.issuances.read",
        "requisitions.returns.create",
        "requisitions.returns.read",
        "requisitions.corrections.create",
        "requisitions.corrections.read",

        // Approvals
        "approvals.workflows.read",
        "approvals.workflows.manage",
        "approvals.inbox.read",

        // Inventory - Categories
        "inventory.categories.read",
        "inventory.categories.create",
        "inventory.categories.update",
        "inventory.categories.delete",

        // Inventory - Items
        "inventory.items.read",
        "inventory.items.create",
        "inventory.items.update",
        "inventory.items.delete",
        "inventory.items.restore",
        "inventory.items.delete-permanent",

        // Inventory - Stock
        "inventory.stock.read",
        "inventory.stock.receive",
        "inventory.stock.issue",
        "inventory.stock.adjust",
        "inventory.stock-card.read",

        // Inventory - Storage Locations
        "inventory.storage-locations.create",
        "inventory.storage-locations.read",
        "inventory.storage-locations.update",
        "inventory.storage-locations.manage",
        "inventory.storage-locations.delete",

        // Inventory - Units
        "inventory.units.read",
        "inventory.units.create",
        "inventory.units.update",
        "inventory.units.delete",

        // Inventory - Warehouses
        "inventory.warehouses.create",
        "inventory.warehouses.read",
        "inventory.warehouses.update",
        "inventory.warehouses.delete",

        // Reporting
        "reports.rsmi.read",

        // Delivery
        "deliveries.read",
        "deliveries.create",
        "deliveries.update",
        "deliveries.dispatch",
        "deliveries.recover",
        "deliver.cancel"
    ];

    public static async Task SeedAsync(
        IdentityDbContext identityDb,
        OrganizationDbContext organizationDb,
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

            var password = Environment.GetEnvironmentVariable(
                "INVENTORY_ADMIN_PASSWORD");

            if (string.IsNullOrWhiteSpace(password))
            {
                throw new InvalidOperationException(
                    "Set the INVENTORY_ADMIN_PASSWORD environment variable " +
                    "before creating the Administrator account.");
            }

            if (password.Length < 12)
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
                    .HashPassword(password),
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

        // 7. Find the Requisition Approver employee.
        var approverEmployee = await organizationDb.Employees
            .SingleOrDefaultAsync(
                x => x.EmployeeNumber == "APPROVER-001",
                cancellationToken);

        if (approverEmployee is null)
        {
            throw new InvalidOperationException(
                "Employee APPROVER-001 was not found. " +
                "Run OrganizationSeeder first.");
        }

        const string approverUserName = "RequisitionApprover";
        const string approverEmail = "requisition.approver@inventory.local";
        const string approverRoleName = "Requisition Approver";

        // 8. Create or reuse the Requisition Approver role.
        var approverRole = await identityDb.Roles
            .SingleOrDefaultAsync(
                x => x.Name == approverRoleName,
                cancellationToken);

        if (approverRole is null)
        {
            approverRole = new Role
            {
                Name = approverRoleName,
                Description =
                    "Reviews and approves or rejects requisitions."
            };

            identityDb.Roles.Add(approverRole);
            await identityDb.SaveChangesAsync(cancellationToken);
        }

        // 9. Assign only the intended seeded permissions to the
        //    Requisition Approver role.
        var approverPermissionCodes = new[]
        {
            "requisitions.read",
            "requisitions.approve",
            "requisitions.reject",
            "approvals.inbox.read"
        };

        foreach (var code in approverPermissionCodes)
        {
            if (!existingPermissions.TryGetValue(
                    code,
                    out var permission))
            {
                throw new InvalidOperationException(
                    $"Required permission '{code}' was not seeded.");
            }

            var assigned = await identityDb.RolePermissions
                .AnyAsync(
                    x => x.RoleId == approverRole.Id &&
                         x.PermissionId == permission.Id,
                    cancellationToken);

            if (!assigned)
            {
                identityDb.RolePermissions.Add(new RolePermission
                {
                    RoleId = approverRole.Id,
                    PermissionId = permission.Id
                });
            }
        }

        await identityDb.SaveChangesAsync(cancellationToken);

        // 10. Create or reuse the Requisition Approver account.
        var approverUser = await identityDb.Users
            .SingleOrDefaultAsync(
                x => x.UserName == approverUserName,
                cancellationToken);

        if (approverUser is null)
        {
            var emailInUse = await identityDb.Users
                .AnyAsync(
                    x => x.Email == approverEmail,
                    cancellationToken);

            if (emailInUse)
            {
                throw new InvalidOperationException(
                    "The approver email is already used by another account.");
            }

            var approverPassword = Environment.GetEnvironmentVariable(
                "INVENTORY_APPROVER_PASSWORD");

            if (string.IsNullOrWhiteSpace(approverPassword))
            {
                throw new InvalidOperationException(
                    "Set INVENTORY_APPROVER_PASSWORD in the environment " +
                    "before creating the approver account.");
            }

            if (approverPassword.Length < 12)
            {
                throw new InvalidOperationException(
                    "The approver password must be at least 12 characters.");
            }

            approverUser = new User
            {
                EmployeeId = approverEmployee.Id,
                UserName = approverUserName,
                Email = approverEmail,
                PasswordHash = new PasswordHashingService()
                    .HashPassword(approverPassword),
                IsActive = true
            };

            identityDb.Users.Add(approverUser);
            await identityDb.SaveChangesAsync(cancellationToken);
        }
        else if (approverUser.EmployeeId != approverEmployee.Id)
        {
            throw new InvalidOperationException(
                "The existing approver account is linked to a different " +
                "employee. No account relinking was performed.");
        }

        // 11. Assign the Requisition Approver role to the approver account.
        var approverRoleAssigned = await identityDb.UserRoles
            .AnyAsync(
                x => x.UserId == approverUser.Id &&
                     x.RoleId == approverRole.Id,
                cancellationToken);

        if (!approverRoleAssigned)
        {
            identityDb.UserRoles.Add(new UserRole
            {
                UserId = approverUser.Id,
                RoleId = approverRole.Id
            });

            await identityDb.SaveChangesAsync(cancellationToken);
        }

        Console.WriteLine(
            $"Approver account ready: {approverUser.UserName}; " +
            $"Role: {approverRole.Name}");
    }
}