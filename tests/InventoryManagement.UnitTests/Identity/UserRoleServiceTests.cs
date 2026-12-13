using Identity.Application.DTOs.Users;
using Identity.Application.Interfaces;
using Identity.Application.Services.UserRoles;
using Identity.Domain.Entities;

namespace InventoryManagement.UnitTests.Identity;

public class UserRoleServiceTests
{
    [Fact]
    public async Task AssignRoleAsync_ValidAssignment_AddsAndReturnsRoles()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var user = CreateUser("jdoe");
        var role = new Role { Name = "Inventory Manager" };
        repository.Users.Add(user);
        repository.Roles.Add(role);

        var service = CreateService(repository);

        // Act
        var roles = await service.AssignRoleAsync(user.Id, role.Id);

        // Assert
        var assignment = Assert.Single(repository.Assignments);
        Assert.Equal(user.Id, assignment.UserId);
        Assert.Equal(role.Id, assignment.RoleId);
        Assert.Equal(
            ["Inventory Manager"],
            roles.Select(item => item.Name).ToArray());
        Assert.Equal(1, repository.SaveChangesCount);
    }

    [Fact]
    public async Task AssignRoleAsync_DuplicateAssignment_ThrowsInvalidOperationException()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var user = CreateUser("jdoe");
        var role = new Role { Name = "Inventory Manager" };
        repository.Users.Add(user);
        repository.Roles.Add(role);
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = role.Id
        });

        var service = CreateService(repository);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.AssignRoleAsync(user.Id, role.Id));
    }

    [Fact]
    public async Task AssignRoleAsync_UnknownUser_ThrowsKeyNotFoundException()
    {
        // Arrange
        var service = CreateService(
            new FakeUserRoleRepository());

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.AssignRoleAsync(
                Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public async Task AssignRoleAsync_UnknownRole_ThrowsKeyNotFoundException()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var user = CreateUser("jdoe");
        repository.Users.Add(user);

        var service = CreateService(repository);

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.AssignRoleAsync(user.Id, Guid.NewGuid()));
    }

    [Fact]
    public async Task AssignRoleAsync_EmptyIds_ThrowArgumentException()
    {
        // Arrange
        var service = CreateService(
            new FakeUserRoleRepository());

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.AssignRoleAsync(Guid.Empty, Guid.NewGuid()));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.AssignRoleAsync(Guid.NewGuid(), Guid.Empty));
    }

    [Fact]
    public async Task GetRolesForUserAsync_ReturnsOnlyAssignedRoles()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var user = CreateUser("jdoe");
        var manager = new Role { Name = "Inventory Manager" };
        var approver = new Role { Name = "Approver" };
        var unassigned = new Role { Name = "Auditor" };
        repository.Users.Add(user);
        repository.Roles.AddRange([manager, approver, unassigned]);
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = manager.Id
        });
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = approver.Id
        });

        var service = CreateService(repository);

        // Act
        var roles = await service.GetRolesForUserAsync(user.Id);

        // Assert
        Assert.Equal(
            ["Approver", "Inventory Manager"],
            roles.Select(role => role.Name).ToArray());
    }

    [Fact]
    public async Task GetRolesForUserAsync_UnknownUser_ThrowsKeyNotFoundException()
    {
        // Arrange
        var service = CreateService(
            new FakeUserRoleRepository());

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.GetRolesForUserAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task RemoveRoleAsync_ExistingAssignment_RemovesOnlyUserRole()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var user = CreateUser("jdoe");
        var manager = new Role { Name = "Inventory Manager" };
        var approver = new Role { Name = "Approver" };
        repository.Users.Add(user);
        repository.Roles.AddRange([manager, approver]);
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = manager.Id
        });
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = approver.Id
        });

        var service = CreateService(repository);

        // Act
        var roles = await service.RemoveRoleAsync(user.Id, manager.Id);

        // Assert
        var remaining = Assert.Single(repository.Assignments);
        Assert.Equal(approver.Id, remaining.RoleId);
        Assert.Single(repository.Users);
        Assert.Equal(2, repository.Roles.Count);
        Assert.Equal(
            ["Approver"],
            roles.Select(role => role.Name).ToArray());
        Assert.Equal(1, repository.SaveChangesCount);
    }

    [Fact]
    public async Task RemoveRoleAsync_MissingAssignment_ThrowsKeyNotFoundException()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var user = CreateUser("jdoe");
        var role = new Role { Name = "Inventory Manager" };
        repository.Users.Add(user);
        repository.Roles.Add(role);

        var service = CreateService(repository);

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.RemoveRoleAsync(user.Id, role.Id));
    }

    [Fact]
    public async Task RemoveRoleAsync_UnknownUser_ThrowsKeyNotFoundException()
    {
        // Arrange
        var service = CreateService(
            new FakeUserRoleRepository());

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.RemoveRoleAsync(
                Guid.NewGuid(), Guid.NewGuid()));
    }

    [Fact]
    public async Task RemoveRoleAsync_UnknownRole_ThrowsKeyNotFoundException()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var user = CreateUser("jdoe");
        repository.Users.Add(user);

        var service = CreateService(repository);

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.RemoveRoleAsync(user.Id, Guid.NewGuid()));
    }

    [Fact]
    public async Task ReplaceRolesAsync_SynchronizesAssignments()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var user = CreateUser("jdoe");
        var manager = new Role { Name = "Inventory Manager" };
        var approver = new Role { Name = "Approver" };
        var auditor = new Role { Name = "Auditor" };
        repository.Users.Add(user);
        repository.Roles.AddRange([manager, approver, auditor]);
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = manager.Id
        });
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = approver.Id
        });

        var service = CreateService(repository);

        // Act
        var roles = await service.ReplaceRolesAsync(
            user.Id, [approver.Id, auditor.Id]);

        // Assert
        Assert.Equal(
            ["Approver", "Auditor"],
            roles.Select(role => role.Name).ToArray());
        Assert.Equal(
            new[] { approver.Id, auditor.Id }.OrderBy(id => id),
            repository.Assignments
                .Select(assignment => assignment.RoleId)
                .OrderBy(id => id));
        Assert.Equal(1, repository.SaveChangesCount);
        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal(1, repository.CommitCount);
    }

    [Fact]
    public async Task ReplaceRolesAsync_EmptyList_ClearsAssignments()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var user = CreateUser("jdoe");
        var manager = new Role { Name = "Inventory Manager" };
        var approver = new Role { Name = "Approver" };
        repository.Users.Add(user);
        repository.Roles.AddRange([manager, approver]);
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = manager.Id
        });
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = approver.Id
        });

        var service = CreateService(repository);

        // Act
        var roles = await service.ReplaceRolesAsync(user.Id, []);

        // Assert
        Assert.Empty(roles);
        Assert.Empty(repository.Assignments);
        Assert.Single(repository.Users);
        Assert.Equal(2, repository.Roles.Count);
        Assert.Equal(1, repository.TransactionCount);
    }

    [Fact]
    public async Task ReplaceRolesAsync_DuplicateIds_AssignsRoleOnce()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var user = CreateUser("jdoe");
        var role = new Role { Name = "Inventory Manager" };
        repository.Users.Add(user);
        repository.Roles.Add(role);

        var service = CreateService(repository);

        // Act
        await service.ReplaceRolesAsync(
            user.Id, [role.Id, role.Id]);

        // Assert
        Assert.Single(repository.Assignments);
    }

    [Fact]
    public async Task ReplaceRolesAsync_UnknownUser_ThrowsKeyNotFoundException()
    {
        // Arrange
        var service = CreateService(
            new FakeUserRoleRepository());

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.ReplaceRolesAsync(
                Guid.NewGuid(), [Guid.NewGuid()]));
    }

    [Fact]
    public async Task ReplaceRolesAsync_UnknownRole_ThrowsAndKeepsAssignments()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var user = CreateUser("jdoe");
        var role = new Role { Name = "Inventory Manager" };
        repository.Users.Add(user);
        repository.Roles.Add(role);
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = role.Id
        });

        var service = CreateService(repository);

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.ReplaceRolesAsync(
                user.Id, [Guid.NewGuid()]));

        var assignment = Assert.Single(repository.Assignments);
        Assert.Equal(role.Id, assignment.RoleId);
        Assert.Equal(0, repository.TransactionCount);
    }

    [Fact]
    public async Task ReplaceRolesAsync_EmptyRoleId_ThrowsArgumentException()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var user = CreateUser("jdoe");
        repository.Users.Add(user);

        var service = CreateService(repository);

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.ReplaceRolesAsync(
                user.Id, [Guid.Empty]));
    }

    [Fact]
    public async Task ReplaceRolesAsync_SaveFailure_RollsBackAssignments()
    {
        // Arrange
        var repository = new FakeUserRoleRepository
        {
            FailOnSave = true
        };
        var user = CreateUser("jdoe");
        var manager = new Role { Name = "Inventory Manager" };
        var approver = new Role { Name = "Approver" };
        repository.Users.Add(user);
        repository.Roles.AddRange([manager, approver]);
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = manager.Id
        });

        var service = CreateService(repository);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.ReplaceRolesAsync(
                user.Id, [approver.Id]));

        var assignment = Assert.Single(repository.Assignments);
        Assert.Equal(manager.Id, assignment.RoleId);
        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal(0, repository.CommitCount);
        Assert.Equal(1, repository.RollbackCount);
    }

    [Fact]
    public async Task GetUsersForRoleAsync_ReturnsAssignedUsersOnly()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var alice = CreateUser("alice");
        var bob = CreateUser("bob");
        var unassigned = CreateUser("charlie");
        var role = new Role { Name = "Inventory Manager" };
        repository.Users.AddRange([alice, bob, unassigned]);
        repository.Roles.Add(role);
        repository.Assignments.Add(new UserRole
        {
            UserId = alice.Id,
            RoleId = role.Id
        });
        repository.Assignments.Add(new UserRole
        {
            UserId = bob.Id,
            RoleId = role.Id
        });

        var service = CreateService(repository);

        // Act
        var users = await service.GetUsersForRoleAsync(role.Id);

        // Assert
        Assert.Equal(
            ["alice", "bob"],
            users.Select(user => user.UserName).ToArray());
        Assert.Equal(
            [alice.Email, bob.Email],
            users.Select(user => user.Email).ToArray());
    }

    [Fact]
    public async Task GetUsersForRoleAsync_UnknownRole_ThrowsKeyNotFoundException()
    {
        // Arrange
        var service = CreateService(
            new FakeUserRoleRepository());

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.GetUsersForRoleAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetUsersForRoleAsync_EmptyRoleId_ThrowsArgumentException()
    {
        // Arrange
        var service = CreateService(
            new FakeUserRoleRepository());

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.GetUsersForRoleAsync(Guid.Empty));
    }

    [Fact]
    public void UserResponse_DoesNotExposeSensitiveFields()
    {
        Assert.Null(typeof(UserResponse).GetProperty("PasswordHash"));
        Assert.Null(typeof(UserResponse).GetProperty("SecurityStamp"));
        Assert.Null(typeof(UserResponse).GetProperty("AccessToken"));
    }

    [Fact]
    public async Task AssignRoleAsync_InvalidatesUserSessions()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var invalidator = new FakeSessionInvalidator();
        var user = CreateUser("jdoe");
        var role = new Role { Name = "Admin2" };
        repository.Users.Add(user);
        repository.Roles.Add(role);

        var service = CreateService(repository, invalidator);

        // Act
        await service.AssignRoleAsync(user.Id, role.Id);

        // Assert
        Assert.Equal([user.Id], invalidator.InvalidatedUserIds);
    }

    [Fact]
    public async Task RemoveRoleAsync_InvalidatesUserSessions()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var invalidator = new FakeSessionInvalidator();
        var user = CreateUser("jdoe");
        var role = new Role { Name = "Admin2" };
        repository.Users.Add(user);
        repository.Roles.Add(role);
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = role.Id
        });

        var service = CreateService(repository, invalidator);

        // Act
        await service.RemoveRoleAsync(user.Id, role.Id);

        // Assert
        Assert.Empty(repository.Assignments);
        Assert.Equal([user.Id], invalidator.InvalidatedUserIds);
    }

    [Fact]
    public async Task ReplaceRolesAsync_NoChanges_DoesNotInvalidateSessions()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var invalidator = new FakeSessionInvalidator();
        var user = CreateUser("jdoe");
        var role = new Role { Name = "Inventory Manager" };
        repository.Users.Add(user);
        repository.Roles.Add(role);
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = role.Id
        });

        var service = CreateService(repository, invalidator);

        // Act
        await service.ReplaceRolesAsync(user.Id, [role.Id]);

        // Assert
        Assert.Empty(invalidator.InvalidatedUserIds);
    }

    [Fact]
    public async Task RemoveRoleAsync_Success_RunsInsideTransaction()
    {
        // Arrange
        var repository = new FakeUserRoleRepository();
        var invalidator = new FakeSessionInvalidator();
        var user = CreateUser("jdoe");
        var role = new Role { Name = "Admin2" };
        repository.Users.Add(user);
        repository.Roles.Add(role);
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = role.Id
        });

        var service = CreateService(repository, invalidator);

        // Act
        await service.RemoveRoleAsync(user.Id, role.Id);

        // Assert
        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal(1, repository.CommitCount);
        Assert.Equal(0, repository.RollbackCount);
        Assert.Equal([user.Id], invalidator.InvalidatedUserIds);
    }

    [Fact]
    public async Task RemoveRoleAsync_SaveFailure_RollsBackAndDoesNotInvalidate()
    {
        // Arrange
        var repository = new FakeUserRoleRepository
        {
            FailOnSave = true
        };
        var invalidator = new FakeSessionInvalidator();
        var user = CreateUser("jdoe");
        var role = new Role { Name = "Admin2" };
        repository.Users.Add(user);
        repository.Roles.Add(role);
        repository.Assignments.Add(new UserRole
        {
            UserId = user.Id,
            RoleId = role.Id
        });

        var service = CreateService(repository, invalidator);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.RemoveRoleAsync(user.Id, role.Id));

        var assignment = Assert.Single(repository.Assignments);
        Assert.Equal(role.Id, assignment.RoleId);
        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal(0, repository.CommitCount);
        Assert.Equal(1, repository.RollbackCount);
        Assert.Empty(invalidator.InvalidatedUserIds);
    }

    [Fact]
    public async Task AssignRoleAsync_SaveFailure_RollsBackAndDoesNotInvalidate()
    {
        // Arrange
        var repository = new FakeUserRoleRepository
        {
            FailOnSave = true
        };
        var invalidator = new FakeSessionInvalidator();
        var user = CreateUser("jdoe");
        var role = new Role { Name = "Admin2" };
        repository.Users.Add(user);
        repository.Roles.Add(role);

        var service = CreateService(repository, invalidator);

        // Act and assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.AssignRoleAsync(user.Id, role.Id));

        Assert.Empty(repository.Assignments);
        Assert.Equal(1, repository.TransactionCount);
        Assert.Equal(0, repository.CommitCount);
        Assert.Equal(1, repository.RollbackCount);
        Assert.Empty(invalidator.InvalidatedUserIds);
    }

    private static UserRoleService CreateService(
        FakeUserRoleRepository repository,
        FakeSessionInvalidator? sessionInvalidator = null)
    {
        return new UserRoleService(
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

    private static User CreateUser(string userName)
    {
        return new User
        {
            EmployeeId = Guid.NewGuid(),
            UserName = userName,
            Email = $"{userName}@inventory.local",
            PasswordHash = "hashed-password"
        };
    }

    private sealed class FakeUserRoleRepository
        : IUserRoleRepository
    {
        public List<User> Users { get; } = [];

        public List<Role> Roles { get; } = [];

        public List<UserRole> Assignments { get; } = [];

        public int SaveChangesCount { get; private set; }

        public int TransactionCount { get; private set; }

        public int CommitCount { get; private set; }

        public int RollbackCount { get; private set; }

        public bool FailOnSave { get; init; }

        public Task<bool> UserExistsAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Users.Any(user => user.Id == userId));
        }

        public Task<bool> RoleExistsAsync(
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Roles.Any(role => role.Id == roleId));
        }

        public Task<bool> AssignmentExistsAsync(
            Guid userId,
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Assignments.Any(assignment =>
                    assignment.UserId == userId &&
                    assignment.RoleId == roleId));
        }

        public Task<IReadOnlyCollection<Guid>>
            GetExistingRoleIdsAsync(
                IReadOnlyCollection<Guid> roleIds,
                CancellationToken cancellationToken = default)
        {
            IReadOnlyCollection<Guid> existingIds = roleIds
                .Where(roleId =>
                    Roles.Any(role => role.Id == roleId))
                .ToArray();

            return Task.FromResult(existingIds);
        }

        public Task<IReadOnlyCollection<Guid>>
            GetAssignedRoleIdsAsync(
                Guid userId,
                CancellationToken cancellationToken = default)
        {
            IReadOnlyCollection<Guid> assignedIds = Assignments
                .Where(assignment => assignment.UserId == userId)
                .Select(assignment => assignment.RoleId)
                .ToArray();

            return Task.FromResult(assignedIds);
        }

        public Task AddAsync(
            UserRole userRole,
            CancellationToken cancellationToken = default)
        {
            Assignments.Add(userRole);
            return Task.CompletedTask;
        }

        public Task AddRangeAsync(
            IReadOnlyCollection<UserRole> userRoles,
            CancellationToken cancellationToken = default)
        {
            Assignments.AddRange(userRoles);
            return Task.CompletedTask;
        }

        public Task<bool> RemoveAsync(
            Guid userId,
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            var assignment = Assignments.FirstOrDefault(item =>
                item.UserId == userId &&
                item.RoleId == roleId);

            if (assignment is null)
                return Task.FromResult(false);

            Assignments.Remove(assignment);

            return Task.FromResult(true);
        }

        public Task RemoveRangeAsync(
            Guid userId,
            IReadOnlyCollection<Guid> roleIds,
            CancellationToken cancellationToken = default)
        {
            Assignments.RemoveAll(assignment =>
                assignment.UserId == userId &&
                roleIds.Contains(assignment.RoleId));

            return Task.CompletedTask;
        }

        public Task RemoveAllForUserAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            Assignments.RemoveAll(
                assignment => assignment.UserId == userId);

            return Task.CompletedTask;
        }

        public Task<IReadOnlyCollection<Role>> GetRolesForUserAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyCollection<Role> roles = Assignments
                .Where(assignment => assignment.UserId == userId)
                .Select(assignment => Roles.Single(
                    role => role.Id == assignment.RoleId))
                .OrderBy(role => role.Name)
                .ToArray();

            return Task.FromResult(roles);
        }

        public Task<IReadOnlyCollection<User>> GetUsersForRoleAsync(
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyCollection<User> users = Assignments
                .Where(assignment => assignment.RoleId == roleId)
                .Select(assignment => Users.Single(
                    user => user.Id == assignment.UserId))
                .OrderBy(user => user.UserName)
                .ToArray();

            return Task.FromResult(users);
        }

        public async Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken = default)
        {
            TransactionCount++;

            var assignmentSnapshot = Assignments
                .Select(assignment => new UserRole
                {
                    UserId = assignment.UserId,
                    RoleId = assignment.RoleId,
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
