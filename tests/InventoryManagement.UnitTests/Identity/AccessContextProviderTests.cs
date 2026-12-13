using BuildingBlocks.Application.Security;
using Identity.Application.Access;
using Identity.Application.Authorization;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Identity;

public class AccessContextProviderTests
{
    [Fact]
    public async Task GetAsync_StandardUser_ResolvesDepartmentAndPermissions()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var departmentId = Guid.NewGuid();
        var user = CreateUser("standard.user");
        var role = new Role { Name = "Inventory Staff" };
        var permission = CreatePermission(
            "requisitions.read", "Read Requisitions");

        SeedAssignment(dbContext, user, role, permission);
        await dbContext.SaveChangesAsync();

        var employeeLookup = new FakeEmployeeAccountLookup(departmentId);
        employeeLookup.ActiveEmployeeIds.Add(user.EmployeeId);

        var provider = CreateProvider(
            dbContext,
            user.Id,
            new FakeEffectivePermissionResolver(dbContext),
            employeeLookup);

        // Act
        var access = await provider.GetAsync();

        // Assert
        Assert.NotNull(access);
        Assert.Equal(user.Id, access.UserId);
        Assert.Equal(user.EmployeeId, access.EmployeeId);
        Assert.Equal(departmentId, access.DepartmentId);
        Assert.False(access.HasGlobalAccess);
        Assert.True(access.HasPermission("requisitions.read"));
        Assert.False(access.HasPermission("data.global.read"));
        Assert.Equal(user.EmployeeId, employeeLookup.LastEmployeeId);
    }

    [Fact]
    public async Task GetAsync_SystemAdministrator_HasGlobalAccess()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var departmentId = Guid.NewGuid();
        var user = CreateUser("administrator");
        var role = new Role { Name = "System Administrator" };
        var globalPermission = CreatePermission(
            "data.global.read", "Global Data Read");

        SeedAssignment(dbContext, user, role, globalPermission);
        await dbContext.SaveChangesAsync();

        var employeeLookup = new FakeEmployeeAccountLookup(departmentId);
        employeeLookup.ActiveEmployeeIds.Add(user.EmployeeId);

        var provider = CreateProvider(
            dbContext,
            user.Id,
            new FakeEffectivePermissionResolver(dbContext),
            employeeLookup);

        // Act
        var access = await provider.GetAsync();

        // Assert
        Assert.NotNull(access);
        Assert.True(access.HasGlobalAccess);
        Assert.Equal(departmentId, access.DepartmentId);
        Assert.Equal(
            ["data.global.read"],
            access.EffectivePermissions);
    }

    [Fact]
    public async Task GetAsync_CustomRoleWithGlobalPermission_HasGlobalAccess()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var user = CreateUser("admin2.user");
        var role = new Role { Name = "Admin2" };
        var globalPermission = CreatePermission(
            "data.global.read", "Global Data Read");

        SeedAssignment(dbContext, user, role, globalPermission);
        await dbContext.SaveChangesAsync();

        var employeeLookup = new FakeEmployeeAccountLookup(
            Guid.NewGuid());
        employeeLookup.ActiveEmployeeIds.Add(user.EmployeeId);

        var provider = CreateProvider(
            dbContext,
            user.Id,
            new FakeEffectivePermissionResolver(dbContext),
            employeeLookup);

        // Act
        var access = await provider.GetAsync();

        // Assert
        Assert.NotNull(access);
        Assert.True(access.HasGlobalAccess);
        Assert.False(access.HasPermission("identity.users.manage"));
        Assert.False(access.HasPermission("requisitions.approve"));
    }

    [Fact]
    public async Task GetAsync_NoAuthenticatedUser_ReturnsNull()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var provider = CreateProvider(
            dbContext,
            null,
            new FakeEffectivePermissionResolver(dbContext),
            new FakeEmployeeAccountLookup(Guid.NewGuid()));

        // Act
        var access = await provider.GetAsync();

        // Assert
        Assert.Null(access);
    }

    [Fact]
    public async Task GetAsync_InactiveUser_ReturnsNull()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var user = CreateUser("inactive.user");
        user.IsActive = false;
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        var provider = CreateProvider(
            dbContext,
            user.Id,
            new FakeEffectivePermissionResolver(dbContext),
            new FakeEmployeeAccountLookup(Guid.NewGuid()));

        // Act
        var access = await provider.GetAsync();

        // Assert
        Assert.Null(access);
    }

    [Fact]
    public async Task GetAsync_InactiveEmployee_LeavesDepartmentNull()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var user = CreateUser("transferred.user");
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        var employeeLookup = new FakeEmployeeAccountLookup(
            Guid.NewGuid());

        var provider = CreateProvider(
            dbContext,
            user.Id,
            new FakeEffectivePermissionResolver(dbContext),
            employeeLookup);

        // Act
        var access = await provider.GetAsync();

        // Assert
        Assert.NotNull(access);
        Assert.Null(access.DepartmentId);
    }

    [Fact]
    public async Task GetAsync_AfterEmployeeTransfer_ResolvesNewDepartment()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var firstDepartmentId = Guid.NewGuid();
        var secondDepartmentId = Guid.NewGuid();
        var user = CreateUser("transferred.user");
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        var employeeLookup = new FakeEmployeeAccountLookup(
            firstDepartmentId);
        employeeLookup.ActiveEmployeeIds.Add(user.EmployeeId);

        var firstRequest = CreateProvider(
            dbContext,
            user.Id,
            new FakeEffectivePermissionResolver(dbContext),
            employeeLookup);

        var firstAccess = await firstRequest.GetAsync();

        // Simulate the employee moving to another department.
        employeeLookup.DepartmentId = secondDepartmentId;

        var secondRequest = CreateProvider(
            dbContext,
            user.Id,
            new FakeEffectivePermissionResolver(dbContext),
            employeeLookup);

        // Act
        var secondAccess = await secondRequest.GetAsync();

        // Assert
        Assert.Equal(firstDepartmentId, firstAccess!.DepartmentId);
        Assert.Equal(secondDepartmentId, secondAccess!.DepartmentId);
    }

    [Fact]
    public async Task GetAsync_CalledTwice_ResolvesOncePerScope()
    {
        // Arrange
        await using var dbContext = CreateContext();

        var user = CreateUser("cached.user");
        dbContext.Users.Add(user);
        await dbContext.SaveChangesAsync();

        var countingResolver = new CountingEffectivePermissionResolver(
            new FakeEffectivePermissionResolver(dbContext));

        var provider = CreateProvider(
            dbContext,
            user.Id,
            countingResolver,
            new FakeEmployeeAccountLookup(Guid.NewGuid()));

        // Act
        var first = await provider.GetAsync();
        var second = await provider.GetAsync();

        // Assert
        Assert.Same(first, second);
        Assert.Equal(1, countingResolver.CallCount);
    }

    private static AccessContextProvider CreateProvider(
        IdentityDbContext dbContext,
        Guid? userId,
        IEffectivePermissionResolver permissionResolver,
        IEmployeeAccountLookup employeeLookup)
    {
        return new AccessContextProvider(
            new FakeCurrentUserAccessor { UserId = userId },
            new UserRepository(dbContext),
            permissionResolver,
            employeeLookup);
    }

    private static void SeedAssignment(
        IdentityDbContext dbContext,
        User user,
        Role role,
        Permission permission)
    {
        dbContext.Users.Add(user);
        dbContext.Roles.Add(role);
        dbContext.Permissions.Add(permission);
        dbContext.UserRoles.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = role.Id
        });
        dbContext.RolePermissions.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionId = permission.Id
        });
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

    private sealed class FakeCurrentUserAccessor : ICurrentUserAccessor
    {
        public Guid? UserId { get; set; }
    }

    private sealed class FakeEmployeeAccountLookup(
        Guid? departmentId) : IEmployeeAccountLookup
    {
        public HashSet<Guid> ActiveEmployeeIds { get; } = [];

        public Guid? LastEmployeeId { get; private set; }

        public Guid? DepartmentId { get; set; } = departmentId;

        public Task<bool> IsActiveEmployeeAsync(
            Guid employeeId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                ActiveEmployeeIds.Contains(employeeId));
        }

        public Task<Guid?> GetActiveDepartmentIdAsync(
            Guid employeeId,
            CancellationToken cancellationToken = default)
        {
            LastEmployeeId = employeeId;

            return Task.FromResult(
                ActiveEmployeeIds.Contains(employeeId)
                    ? DepartmentId
                    : null);
        }
    }

    private sealed class FakeEffectivePermissionResolver
        : IEffectivePermissionResolver
    {
        private readonly EffectivePermissionResolver _inner;

        public FakeEffectivePermissionResolver(
            IdentityDbContext dbContext)
        {
            _inner = new EffectivePermissionResolver(
                new UserRoleRepository(dbContext),
                new RolePermissionRepository(dbContext));
        }

        public Task<EffectivePermissions> ResolveForUserAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            return _inner.ResolveForUserAsync(
                userId,
                cancellationToken);
        }
    }

    private sealed class CountingEffectivePermissionResolver(
        IEffectivePermissionResolver inner)
        : IEffectivePermissionResolver
    {
        public int CallCount { get; private set; }

        public Task<EffectivePermissions> ResolveForUserAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            CallCount++;

            return inner.ResolveForUserAsync(
                userId,
                cancellationToken);
        }
    }
}
