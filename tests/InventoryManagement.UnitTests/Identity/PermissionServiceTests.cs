using Identity.Application.DTOs.Permissions;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Domain.Entities;
using InventoryManagement.UnitTests.Caching;

namespace InventoryManagement.UnitTests.Identity;

public class PermissionServiceTests
{
    [Fact]
    public async Task CreateAsync_ValidRequest_NormalizesCodeAndPersists()
    {
        // Arrange
        var repository = new FakePermissionRepository();
        var service = CreateService(repository);

        var request = new CreatePermissionRequest
        {
            Code = " Inventory.Items.Read ",
            Name = " Read Inventory Items ",
            Description = " Allows viewing inventory items. "
        };

        // Act
        var response = await service.CreateAsync(request);

        // Assert
        var stored = Assert.Single(repository.Permissions);
        Assert.Equal("inventory.items.read", stored.Code);
        Assert.Equal("Read Inventory Items", stored.Name);
        Assert.Equal("Allows viewing inventory items.", stored.Description);
        Assert.NotEqual(default, stored.CreatedUtc);
        Assert.Equal(stored.Id, response.Id);
        Assert.Equal(1, repository.SaveChangesCount);
    }

    [Fact]
    public async Task CreateAsync_CodeWithWhitespace_ThrowsArgumentException()
    {
        // Arrange
        var service = CreateService(new FakePermissionRepository());

        var request = new CreatePermissionRequest
        {
            Code = "inventory items read",
            Name = "Read Inventory Items"
        };

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateAsync(request));
    }

    [Fact]
    public async Task CreateAsync_DuplicateCode_ThrowsInvalidOperationException()
    {
        // Arrange
        var repository = new FakePermissionRepository();
        repository.Permissions.Add(new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        });

        var service = CreateService(repository);

        var request = new CreatePermissionRequest
        {
            Code = "Inventory.Items.Read",
            Name = "Another Name"
        };

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateAsync(request));

        Assert.Contains("already exists", exception.Message);
    }

    [Fact]
    public async Task GetAllAsync_ReturnsPermissionsOrderedByCode()
    {
        // Arrange
        var repository = new FakePermissionRepository();
        repository.Permissions.Add(new Permission
        {
            Code = "inventory.items.update",
            Name = "Update Inventory Items"
        });
        repository.Permissions.Add(new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        });

        var service = CreateService(repository);

        // Act
        var permissions = await service.GetAllAsync();

        // Assert
        Assert.Equal(
            ["inventory.items.read", "inventory.items.update"],
            permissions.Select(permission => permission.Code).ToArray());
    }

    [Fact]
    public async Task GetByIdAsync_ExistingPermission_ReturnsResponse()
    {
        // Arrange
        var repository = new FakePermissionRepository();
        var permission = new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items",
            Description = "Allows viewing inventory items."
        };
        repository.Permissions.Add(permission);

        var service = CreateService(repository);

        // Act
        var response = await service.GetByIdAsync(permission.Id);

        // Assert
        Assert.NotNull(response);
        Assert.Equal(permission.Id, response.Id);
        Assert.Equal("inventory.items.read", response.Code);
        Assert.Equal("Read Inventory Items", response.Name);
    }

    [Fact]
    public async Task GetByIdAsync_UnknownPermission_ReturnsNull()
    {
        // Arrange
        var service = CreateService(
            new FakePermissionRepository());

        // Act
        var response = await service.GetByIdAsync(Guid.NewGuid());

        // Assert
        Assert.Null(response);
    }

    [Fact]
    public async Task UpdateAsync_ValidRequest_UpdatesPermission()
    {
        // Arrange
        var repository = new FakePermissionRepository();
        var permission = new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items",
            Description = "Old description."
        };
        repository.Permissions.Add(permission);

        var service = CreateService(repository);

        var request = new UpdatePermissionRequest
        {
            Code = " Inventory.Items.View ",
            Name = " View Inventory Items ",
            Description = " New description. "
        };

        // Act
        var response = await service.UpdateAsync(permission.Id, request);

        // Assert
        Assert.NotNull(response);
        Assert.Equal("inventory.items.view", permission.Code);
        Assert.Equal("View Inventory Items", permission.Name);
        Assert.Equal("New description.", permission.Description);
        Assert.Equal(1, repository.SaveChangesCount);
    }

    [Fact]
    public async Task UpdateAsync_UnknownPermission_ReturnsNull()
    {
        // Arrange
        var service = CreateService(
            new FakePermissionRepository());

        var request = new UpdatePermissionRequest
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        };

        // Act
        var response = await service.UpdateAsync(
            Guid.NewGuid(), request);

        // Assert
        Assert.Null(response);
    }

    [Fact]
    public async Task UpdateAsync_DuplicateCode_ThrowsInvalidOperationException()
    {
        // Arrange
        var repository = new FakePermissionRepository();
        var permission = new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        };
        repository.Permissions.Add(permission);
        repository.Permissions.Add(new Permission
        {
            Code = "inventory.items.update",
            Name = "Update Inventory Items"
        });

        var service = CreateService(repository);

        var request = new UpdatePermissionRequest
        {
            Code = "Inventory.Items.Update",
            Name = "Read Inventory Items"
        };

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UpdateAsync(permission.Id, request));
    }

    [Fact]
    public async Task UpdateAsync_KeepingOwnCode_Succeeds()
    {
        // Arrange
        var repository = new FakePermissionRepository();
        var permission = new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        };
        repository.Permissions.Add(permission);

        var service = CreateService(repository);

        var request = new UpdatePermissionRequest
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        };

        // Act
        var response = await service.UpdateAsync(permission.Id, request);

        // Assert
        Assert.NotNull(response);
        Assert.Equal("inventory.items.read", permission.Code);
    }

    [Fact]
    public async Task DeleteAsync_UnassignedPermission_RemovesPermission()
    {
        // Arrange
        var repository = new FakePermissionRepository();
        var permission = new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        };
        repository.Permissions.Add(permission);

        var service = CreateService(repository);

        // Act
        var deleted = await service.DeleteAsync(permission.Id);

        // Assert
        Assert.True(deleted);
        Assert.Empty(repository.Permissions);
        Assert.Equal(1, repository.SaveChangesCount);
    }

    [Fact]
    public async Task DeleteAsync_PermissionAssignedToRole_ThrowsInvalidOperationException()
    {
        // Arrange
        var repository = new FakePermissionRepository();
        var permission = new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        };
        repository.Permissions.Add(permission);
        repository.AssignedToRoles.Add(permission.Id);

        var service = CreateService(repository);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.DeleteAsync(permission.Id));

        Assert.Contains("assigned", exception.Message);
        Assert.Single(repository.Permissions);
    }

    [Fact]
    public async Task DeleteAsync_UnknownPermission_ReturnsFalse()
    {
        // Arrange
        var service = CreateService(
            new FakePermissionRepository());

        // Act
        var deleted = await service.DeleteAsync(Guid.NewGuid());

        // Assert
        Assert.False(deleted);
    }

    [Fact]
    public async Task UpdateAsync_ChangingCode_InvalidatesAffectedUsers()
    {
        // Arrange
        var repository = new FakePermissionRepository();
        var invalidator = new FakeSessionInvalidator();
        var permission = new Permission
        {
            Code = "data.global.read",
            Name = "Global Data Read"
        };
        repository.Permissions.Add(permission);

        var service = CreateService(repository, invalidator);

        // Act
        await service.UpdateAsync(
            permission.Id,
            new UpdatePermissionRequest
            {
                Code = "data.global.view",
                Name = permission.Name,
                Description = permission.Description
            });

        // Assert
        Assert.Equal(
            [permission.Id],
            invalidator.InvalidatedPermissionIds);
    }

    [Fact]
    public async Task UpdateAsync_KeepingCode_DoesNotInvalidateSessions()
    {
        // Arrange
        var repository = new FakePermissionRepository();
        var invalidator = new FakeSessionInvalidator();
        var permission = new Permission
        {
            Code = "data.global.read",
            Name = "Global Data Read"
        };
        repository.Permissions.Add(permission);

        var service = CreateService(repository, invalidator);

        // Act
        await service.UpdateAsync(
            permission.Id,
            new UpdatePermissionRequest
            {
                Code = permission.Code,
                Name = "Global Data Read Updated",
                Description = "Updated description."
            });

        // Assert
        Assert.Empty(invalidator.InvalidatedPermissionIds);
    }

    [Fact]
    public async Task UpdateAsync_ChangingCode_RunsInsideTransaction()
    {
        // Arrange
        var repository = new FakePermissionRepository();
        var permission = new Permission
        {
            Code = "data.global.read",
            Name = "Global Data Read"
        };
        repository.Permissions.Add(permission);

        var service = CreateService(repository);

        // Act
        await service.UpdateAsync(
            permission.Id,
            new UpdatePermissionRequest
            {
                Code = "data.global.view",
                Name = permission.Name,
                Description = permission.Description
            });

        // Assert
        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal(1, repository.CommitCount);
        Assert.Equal(0, repository.RollbackCount);
    }

    [Fact]
    public async Task UpdateAsync_SaveFailure_RollsBackTransaction()
    {
        // Arrange
        var repository = new FakePermissionRepository
        {
            FailOnSave = true
        };
        var permission = new Permission
        {
            Code = "data.global.read",
            Name = "Global Data Read"
        };
        repository.Permissions.Add(permission);

        var service = CreateService(repository);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UpdateAsync(
                permission.Id,
                new UpdatePermissionRequest
                {
                    Code = "data.global.view",
                    Name = permission.Name,
                    Description = permission.Description
                }));

        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal(0, repository.CommitCount);
        Assert.Equal(1, repository.RollbackCount);
    }

    [Fact]
    public async Task GetAllAsync_CachesResult_AndCreateInvalidatesCache()
    {
        // Arrange
        var repository = new FakePermissionRepository();
        repository.Permissions.Add(new Permission
        {
            Code = "inventory.items.read",
            Name = "Read Inventory Items"
        });

        var cache = new FakeCacheService();
        var service = new PermissionService(
            repository,
            new FakeSessionInvalidator(),
            null,
            cache);

        var first = await service.GetAllAsync();
        Assert.Single(first);

        // Add a permission directly through the repository; the cache is still served.
        repository.Permissions.Add(new Permission
        {
            Code = "inventory.items.update",
            Name = "Update Inventory Items"
        });

        var second = await service.GetAllAsync();
        Assert.Single(second);

        // Act: creating through the service invalidates the cache.
        await service.CreateAsync(new CreatePermissionRequest
        {
            Code = "inventory.items.delete",
            Name = "Delete Inventory Items"
        });

        var third = await service.GetAllAsync();

        // Assert
        Assert.Equal(3, third.Count);
    }

    private static PermissionService CreateService(
        FakePermissionRepository repository,
        FakeSessionInvalidator? sessionInvalidator = null)
    {
        return new PermissionService(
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

    private sealed class FakePermissionRepository : IPermissionRepository
    {
        public List<Permission> Permissions { get; } = [];

        public HashSet<Guid> AssignedToRoles { get; } = [];

        public int SaveChangesCount { get; private set; }

        public int TransactionCount { get; private set; }

        public int CommitCount { get; private set; }

        public int RollbackCount { get; private set; }

        public bool FailOnSave { get; init; }

        public Task<bool> ExistsByCodeAsync(
            string code,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Permissions.Any(permission => string.Equals(
                    permission.Code, code,
                    StringComparison.OrdinalIgnoreCase)));
        }

        public Task<bool> ExistsByCodeForOtherPermissionAsync(
            string code,
            Guid permissionId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Permissions.Any(permission =>
                    permission.Id != permissionId &&
                    string.Equals(
                        permission.Code, code,
                        StringComparison.OrdinalIgnoreCase)));
        }

        public Task AddAsync(
            Permission permission,
            CancellationToken cancellationToken = default)
        {
            Permissions.Add(permission);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyCollection<Permission>> GetAllAsync(
            CancellationToken cancellationToken = default)
        {
            IReadOnlyCollection<Permission> permissions = Permissions
                .OrderBy(permission => permission.Code)
                .ToArray();

            return Task.FromResult(permissions);
        }

        public Task<Permission?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Permissions.FirstOrDefault(
                    permission => permission.Id == id));
        }

        public Task<Permission?> FindByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Permissions.FirstOrDefault(
                    permission => permission.Id == id));
        }

        public Task<bool> IsAssignedToRolesAsync(
            Guid permissionId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                AssignedToRoles.Contains(permissionId));
        }

        public Task RemoveAsync(
            Permission permission,
            CancellationToken cancellationToken = default)
        {
            Permissions.Remove(permission);
            return Task.CompletedTask;
        }

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken = default)
        {
            TransactionCount++;

            try
            {
                var result = await operation(cancellationToken);

                CommitCount++;

                return result;
            }
            catch
            {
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
