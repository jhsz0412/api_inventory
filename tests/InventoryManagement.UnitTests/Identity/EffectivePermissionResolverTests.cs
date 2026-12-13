using Identity.Application.Authorization;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Identity;

public class EffectivePermissionResolverTests
{
    [Fact]
    public async Task ResolveForUserAsync_UnionsPermissionsFromAllRoles()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var user = CreateUser("jdoe");

        var managerRole = new Role { Name = "Inventory Manager" };
        var approverRole = new Role { Name = "Approver" };

        var readPermission = CreatePermission(
            "inventory.items.read", "Read Inventory Items");
        var approvePermission = CreatePermission(
            "requisitions.approve", "Approve Requisitions");
        var globalPermission = CreatePermission(
            "data.global.read", "Global Data Read");

        dbContext.Users.Add(user);
        dbContext.Roles.AddRange(managerRole, approverRole);
        dbContext.Permissions.AddRange(
            readPermission, approvePermission, globalPermission);
        dbContext.UserRoles.AddRange(
            new UserRole { UserId = user.Id, RoleId = managerRole.Id },
            new UserRole { UserId = user.Id, RoleId = approverRole.Id });
        dbContext.RolePermissions.AddRange(
            new RolePermission
            {
                RoleId = managerRole.Id,
                PermissionId = readPermission.Id
            },
            new RolePermission
            {
                RoleId = managerRole.Id,
                PermissionId = globalPermission.Id
            },
            new RolePermission
            {
                RoleId = approverRole.Id,
                PermissionId = readPermission.Id
            },
            new RolePermission
            {
                RoleId = approverRole.Id,
                PermissionId = approvePermission.Id
            });

        await dbContext.SaveChangesAsync();

        var resolver = CreateResolver(dbContext);

        // Act
        var permissions = await resolver.ResolveForUserAsync(user.Id);

        // Assert
        Assert.Equal(
            ["Approver", "Inventory Manager"],
            permissions.Roles);
        Assert.Equal(
            [
                "data.global.read",
                "inventory.items.read",
                "requisitions.approve"
            ],
            permissions.PermissionCodes);
        Assert.True(permissions.HasPermission("DATA.GLOBAL.READ"));
    }

    [Fact]
    public async Task ResolveForUserAsync_NoRoles_ReturnsEmptyPermissions()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var user = CreateUser("no.roles");
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        var resolver = CreateResolver(dbContext);

        // Act
        var permissions = await resolver.ResolveForUserAsync(user.Id);

        // Assert
        Assert.Empty(permissions.Roles);
        Assert.Empty(permissions.PermissionCodes);
        Assert.False(permissions.HasPermission("data.global.read"));
    }

    [Fact]
    public async Task ResolveForUserAsync_RemovedRolePermission_IsNoLongerGranted()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var user = CreateUser("revoked.user");
        var role = new Role { Name = "Admin2" };
        var globalPermission = CreatePermission(
            "data.global.read", "Global Data Read");

        dbContext.Users.Add(user);
        dbContext.Roles.Add(role);
        dbContext.Permissions.Add(globalPermission);
        dbContext.UserRoles.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = role.Id
        });
        dbContext.RolePermissions.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionId = globalPermission.Id
        });

        await dbContext.SaveChangesAsync();

        var resolver = CreateResolver(dbContext);

        var beforeRevocation = await resolver.ResolveForUserAsync(user.Id);

        // Act: revoke the permission through normal RolePermission management.
        var assignment = await dbContext.RolePermissions.SingleAsync();
        dbContext.RolePermissions.Remove(assignment);
        await dbContext.SaveChangesAsync();

        var afterRevocation = await resolver.ResolveForUserAsync(user.Id);

        // Assert
        Assert.True(beforeRevocation.HasPermission("data.global.read"));
        Assert.False(afterRevocation.HasPermission("data.global.read"));
        Assert.Empty(afterRevocation.PermissionCodes);
    }

    [Fact]
    public async Task ResolveForUserAsync_EmptyUserId_ThrowsArgumentException()
    {
        // Arrange
        await using var dbContext = CreateContext();
        var resolver = CreateResolver(dbContext);

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => resolver.ResolveForUserAsync(Guid.Empty));
    }

    private static EffectivePermissionResolver CreateResolver(
        IdentityDbContext dbContext)
    {
        return new EffectivePermissionResolver(
            new UserRoleRepository(dbContext),
            new RolePermissionRepository(dbContext));
    }

    private static IdentityDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new IdentityDbContext(options);
    }

    private static User CreateUser(string userName)
    {
        return new User
        {
            EmployeeId = Guid.NewGuid(),
            UserName = userName,
            Email = $"{userName}@inventory.local",
            PasswordHash = "hash"
        };
    }

    private static Permission CreatePermission(
        string code,
        string name)
    {
        return new Permission
        {
            Code = code,
            Name = name
        };
    }
}
