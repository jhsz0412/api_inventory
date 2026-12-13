using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Domain.Entities;

namespace InventoryManagement.UnitTests.Identity;

public class RolePermissionServiceTests
{
    [Fact]
    public async Task AssignPermissionsAsync_MultiplePermissions_AddsAllAndReturnsThem()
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

        var service = CreateService(repository);

        // Act
        var permissions = await service.AssignPermissionsAsync(
            role.Id, [read.Id, update.Id]);

        // Assert
        Assert.Equal(2, repository.Assignments.Count);
        Assert.Equal(
            ["inventory.items.read", "inventory.items.update"],
            permissions.Select(permission => permission.Code).ToArray());
        Assert.Equal(1, repository.SaveChangesCount);
        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal(1, repository.CommitCount);
    }

    [Fact]
    public async Task AssignPermissionsAsync_AlreadyAssignedPermission_IsNotDuplicated()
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

        var service = CreateService(repository);

        // Act
        var permissions = await service.AssignPermissionsAsync(
            role.Id, [read.Id, update.Id]);

        // Assert
        Assert.Equal(2, repository.Assignments.Count);
        Assert.Equal(
            ["inventory.items.read", "inventory.items.update"],
            permissions.Select(permission => permission.Code).ToArray());
        Assert.Equal(1, repository.SaveChangesCount);
    }

    [Fact]
    public async Task AssignPermissionsAsync_DuplicateIdsInRequest_AssignsPermissionOnce()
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

        var service = CreateService(repository);

        // Act
        await service.AssignPermissionsAsync(
            role.Id, [permission.Id, permission.Id]);

        // Assert
        Assert.Single(repository.Assignments);
    }

    [Fact]
    public async Task AssignPermissionsAsync_EmptyList_PreservesAssignments()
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

        var service = CreateService(repository);

        // Act
        var permissions = await service.AssignPermissionsAsync(role.Id, []);

        // Assert
        Assert.Single(permissions);
        Assert.Single(repository.Assignments);
        Assert.Equal(0, repository.SaveChangesCount);
        Assert.Equal(0, repository.TransactionCount);
    }

    [Fact]
    public async Task AssignPermissionsAsync_UnknownRole_ThrowsKeyNotFoundException()
    {
        // Arrange
        var service = CreateService(
            new FakeRolePermissionRepository());

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.AssignPermissionsAsync(
                Guid.NewGuid(), [Guid.NewGuid()]));
    }

    [Fact]
    public async Task AssignPermissionsAsync_UnknownPermission_ThrowsKeyNotFoundException()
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

        var service = CreateService(repository);

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.AssignPermissionsAsync(
                role.Id, [permission.Id, Guid.NewGuid()]));

        Assert.Empty(repository.Assignments);
        Assert.Equal(0, repository.TransactionCount);
    }

    [Fact]
    public async Task AssignPermissionsAsync_EmptyPermissionId_ThrowsArgumentException()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository();
        var role = new Role { Name = "Inventory Manager" };
        repository.Roles.Add(role);

        var service = CreateService(repository);

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.AssignPermissionsAsync(
                role.Id, [Guid.Empty]));
    }

    [Fact]
    public async Task AssignPermissionsAsync_SaveFailure_RollsBackAssignments()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository
        {
            FailOnSave = true
        };
        var role = new Role { Name = "Inventory Manager" };
        var permission = new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        };
        repository.Roles.Add(role);
        repository.Permissions.Add(permission);

        var service = CreateService(repository);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.AssignPermissionsAsync(
                role.Id, [permission.Id]));

        Assert.Empty(repository.Assignments);
        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal(0, repository.CommitCount);
        Assert.Equal(1, repository.RollbackCount);
    }

    [Fact]
    public async Task RoleOperations_EmptyRoleId_ThrowArgumentException()
    {
        // Arrange
        var service = CreateService(
            new FakeRolePermissionRepository());

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.AssignPermissionsAsync(Guid.Empty, []));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.ReplacePermissionsAsync(Guid.Empty, []));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.RemoveAllPermissionsAsync(Guid.Empty));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.RemovePermissionAsync(
                Guid.Empty, Guid.NewGuid()));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.GetPermissionsAsync(Guid.Empty));
    }

    [Fact]
    public async Task GetRolesForPermissionAsync_EmptyPermissionId_ThrowsArgumentException()
    {
        // Arrange
        var service = CreateService(
            new FakeRolePermissionRepository());

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.GetRolesForPermissionAsync(Guid.Empty));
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

        var service = CreateService(repository);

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
        var service = CreateService(
            new FakeRolePermissionRepository());

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.GetPermissionsAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetRolesForPermissionAsync_ReturnsAssignedRoles()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository();
        var manager = new Role { Name = "Inventory Manager" };
        var approver = new Role { Name = "Approver" };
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
        repository.Roles.AddRange([manager, approver]);
        repository.Permissions.AddRange([read, update]);
        repository.Assignments.Add(new RolePermission
        {
            RoleId = manager.Id,
            PermissionId = read.Id
        });
        repository.Assignments.Add(new RolePermission
        {
            RoleId = approver.Id,
            PermissionId = read.Id
        });
        repository.Assignments.Add(new RolePermission
        {
            RoleId = approver.Id,
            PermissionId = update.Id
        });

        var service = CreateService(repository);

        // Act
        var roles = await service.GetRolesForPermissionAsync(read.Id);

        // Assert
        Assert.Equal(
            ["Approver", "Inventory Manager"],
            roles.Select(role => role.Name).ToArray());
    }

    [Fact]
    public async Task GetRolesForPermissionAsync_UnknownPermission_ThrowsKeyNotFoundException()
    {
        // Arrange
        var service = CreateService(
            new FakeRolePermissionRepository());

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.GetRolesForPermissionAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task ReplacePermissionsAsync_SynchronizesAssignments()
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
        var delete = new Permission
        {
            Code = "inventory.items.delete",
            Name = "Delete Inventory Items"
        };
        repository.Roles.Add(role);
        repository.Permissions.AddRange([read, update, delete]);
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

        var service = CreateService(repository);

        // Act
        var permissions = await service.ReplacePermissionsAsync(
            role.Id, [update.Id, delete.Id]);

        // Assert
        Assert.Equal(
            ["inventory.items.delete", "inventory.items.update"],
            permissions.Select(permission => permission.Code).ToArray());
        Assert.Equal(
            new[] { update.Id, delete.Id }.OrderBy(id => id),
            repository.Assignments
                .Select(assignment => assignment.PermissionId)
                .OrderBy(id => id));
        Assert.Equal(1, repository.SaveChangesCount);
        Assert.Equal(1, repository.TransactionCount);
    }

    [Fact]
    public async Task ReplacePermissionsAsync_EmptyList_RemovesAllAssignments()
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

        var service = CreateService(repository);

        // Act
        var permissions = await service.ReplacePermissionsAsync(role.Id, []);

        // Assert
        Assert.Empty(permissions);
        Assert.Empty(repository.Assignments);
        Assert.Equal(2, repository.Permissions.Count);
    }

    [Fact]
    public async Task ReplacePermissionsAsync_UnknownPermission_ThrowsAndKeepsAssignments()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository();
        var role = new Role { Name = "Inventory Manager" };
        var read = new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        };
        repository.Roles.Add(role);
        repository.Permissions.Add(read);
        repository.Assignments.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionId = read.Id
        });

        var service = CreateService(repository);

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.ReplacePermissionsAsync(
                role.Id, [Guid.NewGuid()]));

        var assignment = Assert.Single(repository.Assignments);
        Assert.Equal(read.Id, assignment.PermissionId);
        Assert.Equal(0, repository.TransactionCount);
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

        var service = CreateService(repository);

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
        var service = CreateService(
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

        var service = CreateService(repository);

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

        var service = CreateService(repository);

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.RemovePermissionAsync(
                role.Id, permission.Id));
    }

    [Fact]
    public async Task RemoveAllPermissionsAsync_RemovesAssignmentsOnly()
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

        var service = CreateService(repository);

        // Act
        var permissions =
            await service.RemoveAllPermissionsAsync(role.Id);

        // Assert
        Assert.Empty(permissions);
        Assert.Empty(repository.Assignments);
        Assert.Single(repository.Roles);
        Assert.Equal(2, repository.Permissions.Count);
        Assert.Equal(1, repository.SaveChangesCount);
        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal(1, repository.CommitCount);
    }

    [Fact]
    public async Task RemoveAllPermissionsAsync_UnknownRole_ThrowsKeyNotFoundException()
    {
        // Arrange
        var service = CreateService(
            new FakeRolePermissionRepository());

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.RemoveAllPermissionsAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task AssignPermissionsAsync_GlobalReadPermission_InvalidatesRoleUsers()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository();
        var invalidator = new FakeSessionInvalidator();
        var role = new Role { Name = "Admin2" };
        var globalRead = new Permission
        {
            Code = "data.global.read",
            Name = "Global Data Read"
        };
        repository.Roles.Add(role);
        repository.Permissions.Add(globalRead);

        var service = CreateService(repository, invalidator);

        // Act
        await service.AssignPermissionsAsync(role.Id, [globalRead.Id]);

        // Assert
        Assert.Equal([role.Id], invalidator.InvalidatedRoleIds);
    }

    [Fact]
    public async Task RemovePermissionAsync_RevokingGlobalRead_InvalidatesRoleUsers()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository();
        var invalidator = new FakeSessionInvalidator();
        var role = new Role { Name = "Admin2" };
        var globalRead = new Permission
        {
            Code = "data.global.read",
            Name = "Global Data Read"
        };
        repository.Roles.Add(role);
        repository.Permissions.Add(globalRead);
        repository.Assignments.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionId = globalRead.Id
        });

        var service = CreateService(repository, invalidator);

        // Act
        var permissions = await service.RemovePermissionAsync(
            role.Id, globalRead.Id);

        // Assert
        Assert.Empty(permissions);
        Assert.Equal([role.Id], invalidator.InvalidatedRoleIds);
    }

    [Fact]
    public async Task AssignPermissionsAsync_EmptyList_DoesNotInvalidateSessions()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository();
        var invalidator = new FakeSessionInvalidator();
        var role = new Role { Name = "Admin2" };
        repository.Roles.Add(role);

        var service = CreateService(repository, invalidator);

        // Act
        await service.AssignPermissionsAsync(role.Id, []);

        // Assert
        Assert.Empty(invalidator.InvalidatedRoleIds);
    }

    [Fact]
    public async Task RemovePermissionAsync_Success_RunsInsideTransaction()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository();
        var invalidator = new FakeSessionInvalidator();
        var role = new Role { Name = "Admin2" };
        var globalRead = new Permission
        {
            Code = "data.global.read",
            Name = "Global Data Read"
        };
        repository.Roles.Add(role);
        repository.Permissions.Add(globalRead);
        repository.Assignments.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionId = globalRead.Id
        });

        var service = CreateService(repository, invalidator);

        // Act
        await service.RemovePermissionAsync(role.Id, globalRead.Id);

        // Assert
        Assert.Empty(repository.Assignments);
        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal(1, repository.CommitCount);
        Assert.Equal(0, repository.RollbackCount);
        Assert.Equal([role.Id], invalidator.InvalidatedRoleIds);
    }

    [Fact]
    public async Task RemovePermissionAsync_SaveFailure_RollsBackAndDoesNotInvalidate()
    {
        // Arrange
        var repository = new FakeRolePermissionRepository
        {
            FailOnSave = true
        };
        var invalidator = new FakeSessionInvalidator();
        var role = new Role { Name = "Admin2" };
        var globalRead = new Permission
        {
            Code = "data.global.read",
            Name = "Global Data Read"
        };
        repository.Roles.Add(role);
        repository.Permissions.Add(globalRead);
        repository.Assignments.Add(new RolePermission
        {
            RoleId = role.Id,
            PermissionId = globalRead.Id
        });

        var service = CreateService(repository, invalidator);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RemovePermissionAsync(role.Id, globalRead.Id));

        var assignment = Assert.Single(repository.Assignments);
        Assert.Equal(globalRead.Id, assignment.PermissionId);
        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal(0, repository.CommitCount);
        Assert.Equal(1, repository.RollbackCount);
        Assert.Empty(invalidator.InvalidatedRoleIds);
    }

    private static RolePermissionService CreateService(
        FakeRolePermissionRepository repository,
        FakeSessionInvalidator? sessionInvalidator = null)
    {
        return new RolePermissionService(
            repository,
            sessionInvalidator ?? new FakeSessionInvalidator());
    }

    private sealed class FakeSessionInvalidator : ISessionInvalidator
    {
        public List<Guid> InvalidatedUserIds { get; } = [];

        public List<Guid> InvalidatedRoleIds { get; } = [];

        public List<Guid> InvalidatedPermissionIds { get; } = [];

        public Task InvalidateUserAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            InvalidatedUserIds.Add(userId);

            return Task.CompletedTask;
        }

        public Task InvalidateForRoleAsync(
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            InvalidatedRoleIds.Add(roleId);

            return Task.CompletedTask;
        }

        public Task InvalidateForPermissionAsync(
            Guid permissionId,
            CancellationToken cancellationToken = default)
        {
            InvalidatedPermissionIds.Add(permissionId);

            return Task.CompletedTask;
        }
    }

    private sealed class FakeRolePermissionRepository
        : IRolePermissionRepository
    {
        public List<Role> Roles { get; } = [];

        public List<Permission> Permissions { get; } = [];

        public List<RolePermission> Assignments { get; } = [];

        public int SaveChangesCount { get; private set; }

        public int TransactionCount { get; private set; }

        public int CommitCount { get; private set; }

        public int RollbackCount { get; private set; }

        public bool FailOnSave { get; init; }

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

        public Task<IReadOnlyCollection<Guid>>
            GetExistingPermissionIdsAsync(
                IReadOnlyCollection<Guid> permissionIds,
                CancellationToken cancellationToken = default)
        {
            IReadOnlyCollection<Guid> existingIds = permissionIds
                .Where(permissionId =>
                    Permissions.Any(permission =>
                        permission.Id == permissionId))
                .ToArray();

            return Task.FromResult(existingIds);
        }

        public Task<IReadOnlyCollection<Guid>>
            GetAssignedPermissionIdsAsync(
                Guid roleId,
                CancellationToken cancellationToken = default)
        {
            IReadOnlyCollection<Guid> assignedIds = Assignments
                .Where(assignment => assignment.RoleId == roleId)
                .Select(assignment => assignment.PermissionId)
                .ToArray();

            return Task.FromResult(assignedIds);
        }

        public Task AddRangeAsync(
            IReadOnlyCollection<RolePermission> rolePermissions,
            CancellationToken cancellationToken = default)
        {
            Assignments.AddRange(rolePermissions);
            return Task.CompletedTask;
        }

        public Task RemoveRangeAsync(
            Guid roleId,
            IReadOnlyCollection<Guid> permissionIds,
            CancellationToken cancellationToken = default)
        {
            Assignments.RemoveAll(assignment =>
                assignment.RoleId == roleId &&
                permissionIds.Contains(assignment.PermissionId));

            return Task.CompletedTask;
        }

        public Task RemoveAllForRoleAsync(
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            Assignments.RemoveAll(
                assignment => assignment.RoleId == roleId);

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

        public Task<IReadOnlyCollection<Role>>
            GetRolesForPermissionAsync(
                Guid permissionId,
                CancellationToken cancellationToken = default)
        {
            IReadOnlyCollection<Role> roles = Assignments
                .Where(assignment =>
                    assignment.PermissionId == permissionId)
                .Select(assignment => Roles.Single(
                    role => role.Id == assignment.RoleId))
                .OrderBy(role => role.Name)
                .ToArray();

            return Task.FromResult(roles);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken = default)
        {
            TransactionCount++;

            var assignmentSnapshot = Assignments
                .Select(assignment => new RolePermission
                {
                    RoleId = assignment.RoleId,
                    PermissionId = assignment.PermissionId,
                    AssignedUtc = assignment.AssignedUtc
                })
                .ToList();

            try
            {
                var result = await operation(cancellationToken);

                CommitCount++;

                return result;
            }
            catch
            {
                Assignments.Clear();
                Assignments.AddRange(assignmentSnapshot);
                RollbackCount++;

                throw;
            }
        }

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            if (FailOnSave)
            {
                throw new InvalidOperationException(
                    "Simulated save failure.");
            }

            SaveChangesCount++;

            return Task.CompletedTask;
        }
    }
}
