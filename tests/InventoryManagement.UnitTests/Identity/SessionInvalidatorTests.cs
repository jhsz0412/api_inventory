using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Identity;

public class SessionInvalidatorTests
{
    [Fact]
    public async Task InvalidateForRoleAsync_RotatesOnlyAssignedUsers()
    {
        // Arrange
        await using var dbContext = CreateContext();
        var scenario = await SeedScenarioAsync(dbContext);
        var invalidator = new SessionInvalidator(dbContext);

        var originalStamps = await ReadStampsAsync(dbContext);

        // Act
        await invalidator.InvalidateForRoleAsync(scenario.Role1.Id);

        // Assert
        var updatedStamps = await ReadStampsAsync(dbContext);

        Assert.NotEqual(
            originalStamps[scenario.User1.Id],
            updatedStamps[scenario.User1.Id]);
        Assert.NotEqual(
            originalStamps[scenario.User2.Id],
            updatedStamps[scenario.User2.Id]);
        Assert.Equal(
            originalStamps[scenario.User3.Id],
            updatedStamps[scenario.User3.Id]);
        Assert.Equal(
            originalStamps[scenario.User4.Id],
            updatedStamps[scenario.User4.Id]);
    }

    [Fact]
    public async Task InvalidateForPermissionAsync_RotatesUsersInheritingPermission()
    {
        // Arrange
        await using var dbContext = CreateContext();
        var scenario = await SeedScenarioAsync(dbContext);
        var invalidator = new SessionInvalidator(dbContext);

        var originalStamps = await ReadStampsAsync(dbContext);

        // Act
        await invalidator.InvalidateForPermissionAsync(
            scenario.GlobalPermission.Id);

        // Assert
        var updatedStamps = await ReadStampsAsync(dbContext);

        Assert.NotEqual(
            originalStamps[scenario.User1.Id],
            updatedStamps[scenario.User1.Id]);
        Assert.NotEqual(
            originalStamps[scenario.User2.Id],
            updatedStamps[scenario.User2.Id]);
        Assert.Equal(
            originalStamps[scenario.User3.Id],
            updatedStamps[scenario.User3.Id]);
        Assert.Equal(
            originalStamps[scenario.User4.Id],
            updatedStamps[scenario.User4.Id]);
    }

    [Fact]
    public async Task InvalidateUserAsync_RotatesOnlyThatUser()
    {
        // Arrange
        await using var dbContext = CreateContext();
        var scenario = await SeedScenarioAsync(dbContext);
        var invalidator = new SessionInvalidator(dbContext);

        var originalStamps = await ReadStampsAsync(dbContext);

        // Act
        await invalidator.InvalidateUserAsync(scenario.User4.Id);

        // Assert
        var updatedStamps = await ReadStampsAsync(dbContext);

        Assert.NotEqual(
            originalStamps[scenario.User4.Id],
            updatedStamps[scenario.User4.Id]);
        Assert.Equal(
            originalStamps[scenario.User1.Id],
            updatedStamps[scenario.User1.Id]);
        Assert.Equal(
            originalStamps[scenario.User2.Id],
            updatedStamps[scenario.User2.Id]);
        Assert.Equal(
            originalStamps[scenario.User3.Id],
            updatedStamps[scenario.User3.Id]);
    }

    [Theory]
    [InlineData("user")]
    [InlineData("role")]
    [InlineData("permission")]
    public async Task InvalidationMethods_EmptyId_ThrowArgumentException(
        string operation)
    {
        // Arrange
        await using var dbContext = CreateContext();
        var invalidator = new SessionInvalidator(dbContext);

        // Act and assert
        switch (operation)
        {
            case "user":
                await Assert.ThrowsAsync<ArgumentException>(
                    () => invalidator.InvalidateUserAsync(Guid.Empty));
                break;

            case "role":
                await Assert.ThrowsAsync<ArgumentException>(
                    () => invalidator.InvalidateForRoleAsync(Guid.Empty));
                break;

            default:
                await Assert.ThrowsAsync<ArgumentException>(
                    () => invalidator.InvalidateForPermissionAsync(
                        Guid.Empty));
                break;
        }
    }

    private static async Task<Dictionary<Guid, string>> ReadStampsAsync(
        IdentityDbContext dbContext)
    {
        dbContext.ChangeTracker.Clear();

        return await dbContext.Users
            .AsNoTracking()
            .ToDictionaryAsync(
                user => user.Id,
                user => user.SecurityStamp);
    }

    private static async Task<Scenario> SeedScenarioAsync(
        IdentityDbContext dbContext)
    {
        var user1 = CreateUser("user1");
        var user2 = CreateUser("user2");
        var user3 = CreateUser("user3");
        var user4 = CreateUser("user4");

        var role1 = new Role { Name = "System Administrator" };
        var role2 = new Role { Name = "Inventory Staff" };

        var globalPermission = new Permission
        {
            Code = "data.global.read",
            Name = "Global Data Read"
        };

        var readPermission = new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        };

        dbContext.Users.AddRange(user1, user2, user3, user4);
        dbContext.Roles.AddRange(role1, role2);
        dbContext.Permissions.AddRange(globalPermission, readPermission);

        dbContext.UserRoles.AddRange(
            new UserRole { UserId = user1.Id, RoleId = role1.Id },
            new UserRole { UserId = user2.Id, RoleId = role1.Id },
            new UserRole { UserId = user3.Id, RoleId = role2.Id });

        dbContext.RolePermissions.AddRange(
            new RolePermission
            {
                RoleId = role1.Id,
                PermissionId = globalPermission.Id
            },
            new RolePermission
            {
                RoleId = role2.Id,
                PermissionId = readPermission.Id
            });

        await dbContext.SaveChangesAsync();

        return new Scenario(
            user1, user2, user3, user4,
            role1, role2,
            globalPermission, readPermission);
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

    private sealed record Scenario(
        User User1,
        User User2,
        User User3,
        User User4,
        Role Role1,
        Role Role2,
        Permission GlobalPermission,
        Permission ReadPermission);
}
