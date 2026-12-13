using Identity.Application.DTOs.Roles;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Domain.Entities;

namespace InventoryManagement.UnitTests.Identity;

public class RoleServiceTests
{
    [Fact]
    public async Task CreateAsync_ValidRequest_PersistsTrimmedRole()
    {
        // Arrange
        var repository = new FakeRoleRepository();
        var service = CreateService(repository);

        var request = new CreateRoleRequest
        {
            Name = " Inventory Manager ",
            Description = " Manages inventory operations. "
        };

        // Act
        var response = await service.CreateAsync(request);

        // Assert
        var stored = Assert.Single(repository.Roles);
        Assert.Equal("Inventory Manager", stored.Name);
        Assert.Equal("Manages inventory operations.", stored.Description);
        Assert.NotEqual(default, stored.CreatedUtc);
        Assert.Equal(stored.Id, response.Id);
        Assert.Equal(1, repository.SaveChangesCount);
    }

    [Fact]
    public async Task CreateAsync_TooShortName_ThrowsArgumentException()
    {
        // Arrange
        var service = CreateService(new FakeRoleRepository());

        var request = new CreateRoleRequest { Name = "A" };

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.CreateAsync(request));
    }

    [Fact]
    public async Task CreateAsync_DuplicateName_ThrowsInvalidOperationException()
    {
        // Arrange
        var repository = new FakeRoleRepository();
        repository.Roles.Add(new Role { Name = "Inventory Manager" });

        var service = CreateService(repository);

        var request = new CreateRoleRequest
        {
            Name = "inventory manager"
        };

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateAsync(request));

        Assert.Contains("already exists", exception.Message);
    }

    [Fact]
    public async Task GetAllAsync_ReturnsRolesOrderedByName()
    {
        // Arrange
        var repository = new FakeRoleRepository();
        repository.Roles.Add(new Role { Name = "Viewer" });
        repository.Roles.Add(new Role { Name = "Administrator" });

        var service = CreateService(repository);

        // Act
        var roles = await service.GetAllAsync();

        // Assert
        Assert.Equal(
            ["Administrator", "Viewer"],
            roles.Select(role => role.Name).ToArray());
    }

    [Fact]
    public async Task GetByIdAsync_ExistingRole_ReturnsResponse()
    {
        // Arrange
        var repository = new FakeRoleRepository();
        var role = new Role
        {
            Name = "Inventory Manager",
            Description = "Manages inventory operations."
        };
        repository.Roles.Add(role);

        var service = CreateService(repository);

        // Act
        var response = await service.GetByIdAsync(role.Id);

        // Assert
        Assert.NotNull(response);
        Assert.Equal(role.Id, response.Id);
        Assert.Equal("Inventory Manager", response.Name);
        Assert.Equal("Manages inventory operations.", response.Description);
    }

    [Fact]
    public async Task GetByIdAsync_UnknownRole_ReturnsNull()
    {
        // Arrange
        var service = CreateService(new FakeRoleRepository());

        // Act
        var response = await service.GetByIdAsync(Guid.NewGuid());

        // Assert
        Assert.Null(response);
    }

    [Fact]
    public async Task UpdateAsync_ValidRequest_UpdatesRole()
    {
        // Arrange
        var repository = new FakeRoleRepository();
        var role = new Role
        {
            Name = "Old Name",
            Description = "Old description."
        };
        repository.Roles.Add(role);

        var service = CreateService(repository);

        var request = new UpdateRoleRequest
        {
            Name = " New Name ",
            Description = " New description. "
        };

        // Act
        var response = await service.UpdateAsync(role.Id, request);

        // Assert
        Assert.NotNull(response);
        Assert.Equal("New Name", role.Name);
        Assert.Equal("New description.", role.Description);
        Assert.Equal(1, repository.SaveChangesCount);
    }

    [Fact]
    public async Task UpdateAsync_UnknownRole_ReturnsNull()
    {
        // Arrange
        var service = CreateService(new FakeRoleRepository());

        var request = new UpdateRoleRequest { Name = "New Name" };

        // Act
        var response = await service.UpdateAsync(
            Guid.NewGuid(), request);

        // Assert
        Assert.Null(response);
    }

    [Fact]
    public async Task UpdateAsync_DuplicateName_ThrowsInvalidOperationException()
    {
        // Arrange
        var repository = new FakeRoleRepository();
        var role = new Role { Name = "First Role" };
        repository.Roles.Add(role);
        repository.Roles.Add(new Role { Name = "Second Role" });

        var service = CreateService(repository);

        var request = new UpdateRoleRequest { Name = "Second Role" };

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UpdateAsync(role.Id, request));
    }

    [Fact]
    public async Task UpdateAsync_KeepingOwnName_Succeeds()
    {
        // Arrange
        var repository = new FakeRoleRepository();
        var role = new Role { Name = "Inventory Manager" };
        repository.Roles.Add(role);

        var service = CreateService(repository);

        var request = new UpdateRoleRequest { Name = "Inventory Manager" };

        // Act
        var response = await service.UpdateAsync(role.Id, request);

        // Assert
        Assert.NotNull(response);
        Assert.Equal("Inventory Manager", role.Name);
    }

    [Fact]
    public async Task DeleteAsync_UnassignedRole_RemovesRole()
    {
        // Arrange
        var repository = new FakeRoleRepository();
        var role = new Role { Name = "Temporary Role" };
        repository.Roles.Add(role);

        var service = CreateService(repository);

        // Act
        var deleted = await service.DeleteAsync(role.Id);

        // Assert
        Assert.True(deleted);
        Assert.Empty(repository.Roles);
        Assert.Equal(1, repository.SaveChangesCount);
    }

    [Fact]
    public async Task DeleteAsync_RoleAssignedToUsers_ThrowsInvalidOperationException()
    {
        // Arrange
        var repository = new FakeRoleRepository();
        var role = new Role { Name = "Assigned Role" };
        repository.Roles.Add(role);
        repository.AssignedToUsers.Add(role.Id);

        var service = CreateService(repository);

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.DeleteAsync(role.Id));

        Assert.Contains("assigned", exception.Message);
        Assert.Single(repository.Roles);
    }

    [Fact]
    public async Task DeleteAsync_UnknownRole_ReturnsFalse()
    {
        // Arrange
        var service = CreateService(new FakeRoleRepository());

        // Act
        var deleted = await service.DeleteAsync(Guid.NewGuid());

        // Assert
        Assert.False(deleted);
    }

    [Fact]
    public async Task UpdateAsync_RenamingRole_InvalidatesAffectedUsers()
    {
        // Arrange
        var repository = new FakeRoleRepository();
        var invalidator = new FakeSessionInvalidator();
        var role = new Role { Name = "Inventory Manager" };
        repository.Roles.Add(role);

        var service = CreateService(repository, invalidator);

        // Act
        await service.UpdateAsync(
            role.Id,
            new UpdateRoleRequest
            {
                Name = "Inventory Supervisor",
                Description = role.Description
            });

        // Assert
        Assert.Equal([role.Id], invalidator.InvalidatedRoleIds);
    }

    [Fact]
    public async Task UpdateAsync_KeepingName_DoesNotInvalidateSessions()
    {
        // Arrange
        var repository = new FakeRoleRepository();
        var invalidator = new FakeSessionInvalidator();
        var role = new Role { Name = "Inventory Manager" };
        repository.Roles.Add(role);

        var service = CreateService(repository, invalidator);

        // Act
        await service.UpdateAsync(
            role.Id,
            new UpdateRoleRequest
            {
                Name = role.Name,
                Description = "Updated description."
            });

        // Assert
        Assert.Empty(invalidator.InvalidatedRoleIds);
    }

    [Fact]
    public async Task UpdateAsync_RenamingRole_RunsInsideTransaction()
    {
        // Arrange
        var repository = new FakeRoleRepository();
        var role = new Role { Name = "Inventory Manager" };
        repository.Roles.Add(role);

        var service = CreateService(repository);

        // Act
        await service.UpdateAsync(
            role.Id,
            new UpdateRoleRequest
            {
                Name = "Inventory Supervisor",
                Description = role.Description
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
        var repository = new FakeRoleRepository
        {
            FailOnSave = true
        };
        var role = new Role { Name = "Inventory Manager" };
        repository.Roles.Add(role);

        var service = CreateService(repository);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UpdateAsync(
                role.Id,
                new UpdateRoleRequest
                {
                    Name = "Inventory Supervisor",
                    Description = role.Description
                }));

        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal(0, repository.CommitCount);
        Assert.Equal(1, repository.RollbackCount);
    }

    private static RoleService CreateService(
        FakeRoleRepository repository,
        FakeSessionInvalidator? sessionInvalidator = null)
    {
        return new RoleService(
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

    private sealed class FakeRoleRepository : IRoleRepository
    {
        public List<Role> Roles { get; } = [];

        public HashSet<Guid> AssignedToUsers { get; } = [];

        public int SaveChangesCount { get; private set; }

        public int TransactionCount { get; private set; }

        public int CommitCount { get; private set; }

        public int RollbackCount { get; private set; }

        public bool FailOnSave { get; init; }

        public Task<bool> ExistsByNameAsync(
            string name,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Roles.Any(role => string.Equals(
                    role.Name, name,
                    StringComparison.OrdinalIgnoreCase)));
        }

        public Task<bool> ExistsByNameForOtherRoleAsync(
            string name,
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Roles.Any(role =>
                    role.Id != roleId &&
                    string.Equals(
                        role.Name, name,
                        StringComparison.OrdinalIgnoreCase)));
        }

        public Task AddAsync(
            Role role,
            CancellationToken cancellationToken = default)
        {
            Roles.Add(role);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyCollection<Role>> GetAllAsync(
            CancellationToken cancellationToken = default)
        {
            IReadOnlyCollection<Role> roles = Roles
                .OrderBy(role => role.Name)
                .ToArray();

            return Task.FromResult(roles);
        }

        public Task<Role?> GetByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Roles.FirstOrDefault(role => role.Id == id));
        }

        public Task<Role?> FindByIdAsync(
            Guid id,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Roles.FirstOrDefault(role => role.Id == id));
        }

        public Task<bool> IsAssignedToUsersAsync(
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(AssignedToUsers.Contains(roleId));
        }

        public Task RemoveAsync(
            Role role,
            CancellationToken cancellationToken = default)
        {
            Roles.Remove(role);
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
