using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Domain.Entities;

namespace InventoryManagement.UnitTests.Identity;

public class RolePermissionServiceTests
{
    [Fact]
    public async Task AssignPermissionAsync_ValidAssignment_AddsAndReturnsPermissions()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository();
        var role = new Role { Name = "Inventory Manager" };
        var permission = new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        };
        repository.Roles.Add(role);
        repository.Permissions.Add(permission);

        var service = new RolePermissionService(repository);

        // Act
        var permissions = await service.AssignPermissionAsync(
            role.Id, permission.Id);

        // Assert
        var assignment = Assert.Single(repository.Assignments);
        Assert.Equal(role.Id, assignment.RoleId);
        Assert.Equal(permission.Id, assignment.PermissionId);
        Assert.Single(permissions);
        Assert.Equal("inventory.items.read", permissions.Single().Code);
        Assert.Equal(1, repository.SaveChangesCount);
    }

    [Fact]
    public async Task AssignPermissionAsync_DuplicateAssignment_ThrowsInvalidOperationException()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository();
        var role = new Role { Name = "Inventory Manager" };
        var permission = new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        };
        repository.Roles.Add(role);
        repository.Permissions.Add(permission);
        repository.Assignments.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionId = permission.Id
        });

        var service = new RolePermissionService(repository);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.AssignPermissionAsync(role.Id, permission.Id));
    }

    [Fact]
    public async Task AssignPermissionAsync_UnknownRole_ThrowsKeyNotFoundException()
    {
        // Arrange
        var service = new RolePermissionService(
            new FakeRolePermissionRepository());

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.AssignPermissionAsync(
                Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public async Task AssignPermissionAsync_UnknownPermission_ThrowsKeyNotFoundException()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository();
        var role = new Role { Name = "Inventory Manager" };
        repository.Roles.Add(role);

        var service = new RolePermissionService(repository);

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.AssignPermissionAsync(
                role.Id, Guid.NewGuid()));
    }

    [Fact]
    public async Task GetPermissionsAsync_ReturnsOnlyAssignedPermissions()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository();
        var role = new Role { Name = "Inventory Manager" };
        var read = new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        };
        var update = new Permission
        {
            Code = "inventory.items.update",
            Name = "Update Inventory Items"
        };
        var unassigned = new Permission
        {
            Code = "inventory.items.delete",
            Name = "Delete Inventory Items"
        };
        repository.Roles.Add(role);
        repository.Permissions.AddRange([read, update, unassigned]);
        repository.Assignments.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionId = read.Id
        });
        repository.Assignments.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionId = update.Id
        });

        var service = new RolePermissionService(repository);

        // Act
        var permissions = await service.GetPermissionsAsync(role.Id);

        // Assert
        Assert.Equal(
            ["inventory.items.read", "inventory.items.update"],
            permissions.Select(permission => permission.Code).ToArray());
    }

    [Fact]
    public async Task GetPermissionsAsync_UnknownRole_ThrowsKeyNotFoundException()
    {
        // Arrange
        var service = new RolePermissionService(
            new FakeRolePermissionRepository());

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.GetPermissionsAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task RemovePermissionAsync_ExistingAssignment_RemovesOnlyThatPermission()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository();
        var role = new Role { Name = "Inventory Manager" };
        var read = new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        };
        var update = new Permission
        {
            Code = "inventory.items.update",
            Name = "Update Inventory Items"
        };
        repository.Roles.Add(role);
        repository.Permissions.AddRange([read, update]);
        repository.Assignments.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionId = read.Id
        });
        repository.Assignments.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionId = update.Id
        });

        var service = new RolePermissionService(repository);

        // Act
        var permissions = await service.RemovePermissionAsync(
            role.Id, read.Id);

        // Assert
        var remaining = Assert.Single(repository.Assignments);
        Assert.Equal(update.Id, remaining.PermissionId);
        Assert.Equal(
            ["inventory.items.update"],
            permissions.Select(permission => permission.Code).ToArray());
        Assert.Equal(2, repository.Permissions.Count);
        Assert.Equal(1, repository.SaveChangesCount);
    }

    [Fact]
    public async Task RemovePermissionAsync_UnknownRole_ThrowsKeyNotFoundException()
    {
        // Arrange
        var service = new RolePermissionService(
            new FakeRolePermissionRepository());

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.RemovePermissionAsync(
                Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public async Task RemovePermissionAsync_UnknownPermission_ThrowsKeyNotFoundException()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository();
        var role = new Role { Name = "Inventory Manager" };
        repository.Roles.Add(role);

        var service = new RolePermissionService(repository);

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.RemovePermissionAsync(
                role.Id, Guid.NewGuid()));
    }

    [Fact]
    public async Task RemovePermissionAsync_MissingAssignment_ThrowsKeyNotFoundException()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository();
        var role = new Role { Name = "Inventory Manager" };
        var permission = new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        };
        repository.Roles.Add(role);
        repository.Permissions.Add(permission);

        var service = new RolePermissionService(repository);

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.RemovePermissionAsync(
                role.Id, permission.Id));
    }

    private sealed class FakeRolePermissionRepository
        : IRolePermissionRepository
    {
        public List<Role> Roles { get; } = [];

        public List<Permission> Permissions { get; } = [];

        public List<RolePermission> Assignments { get; } = [];

        public int SaveChangesCount { get; private set; }

        public Task<bool> RoleExistsAsync(
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Roles.Any(role => role.Id == roleId));
        }

        public Task<bool> PermissionExistsAsync(
            Guid permissionId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Permissions.Any(permission => permission.Id == permissionId));
        }

        public Task<bool> AssignmentExistsAsync(
            Guid roleId,
            Guid permissionId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Assignments.Any(assignment =>
                    assignment.RoleId == roleId &&
                    assignment.PermissionId == permissionId));
        }

        public Task AddAsync(
            RolePermission rolePermission,
            CancellationToken cancellationToken = default)
        {
            Assignments.Add(rolePermission);
            return Task.CompletedTask;
        }

        public Task<bool> RemoveAsync(
            Guid roleId,
            Guid permissionId,
            CancellationToken cancellationToken = default)
        {
            var assignment = Assignments.FirstOrDefault(item =>
                item.RoleId == roleId &&
                item.PermissionId == permissionId);

            if (assignment is null)
                return Task.FromResult(false);

            Assignments.Remove(assignment);

            return Task.FromResult(true);
        }

        public Task<IReadOnlyCollection<Permission>>
            GetPermissionsForRoleAsync(
                Guid roleId,
                CancellationToken cancellationToken = default)
        {
            IReadOnlyCollection<Permission> permissions = Assignments
                .Where(assignment => assignment.RoleId == roleId)
                .Select(assignment => Permissions.Single(
                    permission => permission.Id == assignment.PermissionId))
                .OrderBy(permission => permission.Code)
                .ToArray();

            return Task.FromResult(permissions);
        }

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            SaveChangesCount++;
            return Task.CompletedTask;
        }
    }
}
