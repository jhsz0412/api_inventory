using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using InventoryManagement.Api.Integrations;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Identity;

public class EmployeeUserAccountSynchronizerTests
{
    [Fact]
    public async Task InvalidateSessionsAsync_LinkedUser_RotatesSecurityStamp()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var employeeId = Guid.NewGuid();

        var user = new User
        {
            EmployeeId = employeeId,
            UserName = "jane.doe",
            Email = "jane.doe@example.com",
            PasswordHash = "hash",
            SecurityStamp = "original-stamp"
        };

        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        var synchronizer = new EmployeeUserAccountSynchronizer(dbContext);

        // Act
        await synchronizer.InvalidateSessionsAsync(employeeId);

        // Assert
        Assert.NotEqual("original-stamp", user.SecurityStamp);
        Assert.True(user.IsActive);
    }

    [Fact]
    public async Task InvalidateSessionsAsync_EmployeeWithoutUser_DoesNothing()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var synchronizer = new EmployeeUserAccountSynchronizer(dbContext);

        // Act and assert (no exception is thrown).
        await synchronizer.InvalidateSessionsAsync(Guid.NewGuid());

        Assert.Empty(await dbContext.Users.ToListAsync());
    }

    [Fact]
    public async Task InvalidateSessionsAsync_EmptyEmployeeId_DoesNothing()
    {
        // Arrange
        await using var dbContext = CreateDbContext();

        var user = new User
        {
            EmployeeId = Guid.Empty,
            UserName = "legacy.user",
            Email = "legacy.user@example.com",
            PasswordHash = "hash",
            SecurityStamp = "original-stamp"
        };

        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        var synchronizer = new EmployeeUserAccountSynchronizer(dbContext);

        // Act
        await synchronizer.InvalidateSessionsAsync(Guid.Empty);

        // Assert
        Assert.Equal("original-stamp", user.SecurityStamp);
    }

    private static IdentityDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase($"identity-{Guid.NewGuid()}")
            .Options;

        return new IdentityDbContext(options);
    }
}
