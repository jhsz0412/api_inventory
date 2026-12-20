using Identity.Application.Authorization;
using Identity.Application.DTOs.Users;
using Identity.Application.Interfaces;
using Identity.Application.Services;
using Identity.Domain.Entities;
using Identity.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Identity;

public class UserServiceTests
{
    private static readonly Guid ActiveEmployeeId = Guid.NewGuid();
    private static readonly Guid OtherActiveEmployeeId = Guid.NewGuid();

    [Fact]
    public async Task GetAllAsync_ReturnsAllUsersWithoutPasswordHash()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        SeedUser(repository, "b.user", "b.user@example.com");
        SeedUser(repository, "a.user", "a.user@example.com");

        // Act
        var users = await service.GetAllAsync();

        // Assert
        Assert.Equal(2, users.Count);
        Assert.Equal(
            ["a.user", "b.user"],
            users.Select(user => user.UserName).ToArray());
        Assert.All(
            users,
            user => Assert.NotEqual(Guid.Empty, user.EmployeeId));
    }

    [Fact]
    public async Task GetByIdAsync_ExistingUser_ReturnsResponse()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "jane.doe", "jane.doe@example.com");

        // Act
        var response = await service.GetByIdAsync(user.Id);

        // Assert
        Assert.NotNull(response);
        Assert.Equal(user.Id, response.Id);
        Assert.Equal(user.EmployeeId, response.EmployeeId);
        Assert.Equal("jane.doe", response.UserName);
        Assert.Equal("jane.doe@example.com", response.Email);
        Assert.True(response.IsActive);
    }

    [Fact]
    public async Task GetByIdAsync_UnknownUser_ReturnsNull()
    {
        // Arrange
        var service = CreateService(
            out _, out _, out _);

        // Act
        var response = await service.GetByIdAsync(Guid.NewGuid());

        // Assert
        Assert.Null(response);
    }

    [Fact]
    public async Task GetByIdAsync_EmptyId_ReturnsNull()
    {
        // Arrange
        var service = CreateService(
            out _, out _, out _);

        // Act
        var response = await service.GetByIdAsync(Guid.Empty);

        // Assert
        Assert.Null(response);
    }

    [Fact]
    public async Task CreateAsync_ValidRequest_HashesPasswordAndPersistsUser()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var request = new CreateUserRequest
        {
            EmployeeId = ActiveEmployeeId,
            UserName = " new.user ",
            Email = " New.User@Example.com ",
            Password = "SuperSecret123!"
        };

        // Act
        var response = await service.CreateAsync(request);

        // Assert
        var stored = Assert.Single(repository.Users);
        Assert.Equal("new.user", stored.UserName);
        Assert.Equal("new.user@example.com", stored.Email);
        Assert.Equal("hash:SuperSecret123!", stored.PasswordHash);
        Assert.NotEqual(request.Password, stored.PasswordHash);
        Assert.True(stored.IsActive);
        Assert.Equal(1, repository.SaveChangesCount);
        Assert.Equal(stored.Id, response.Id);
    }

    [Fact]
    public async Task CreateAsync_DuplicateUserName_ThrowsInvalidOperationException()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        SeedUser(repository, "existing.user", "existing@example.com");

        var request = new CreateUserRequest
        {
            EmployeeId = ActiveEmployeeId,
            UserName = "existing.user",
            Email = "another@example.com",
            Password = "SuperSecret123!"
        };

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateAsync(request));

        Assert.Equal("The username is already in use.", exception.Message);
    }

    [Fact]
    public async Task CreateAsync_DuplicateEmail_ThrowsInvalidOperationException()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        SeedUser(repository, "existing.user", "existing@example.com");

        var request = new CreateUserRequest
        {
            EmployeeId = ActiveEmployeeId,
            UserName = "another.user",
            Email = "Existing@Example.com",
            Password = "SuperSecret123!"
        };

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateAsync(request));

        Assert.Equal("The email is already in use.", exception.Message);
    }

    [Fact]
    public async Task CreateAsync_InactiveEmployee_ThrowsInvalidOperationException()
    {
        // Arrange
        var service = CreateService(
            out _,
            out _,
            out _);

        var request = new CreateUserRequest
        {
            EmployeeId = Guid.NewGuid(),
            UserName = "new.user",
            Email = "new.user@example.com",
            Password = "SuperSecret123!"
        };

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateAsync(request));

        Assert.Equal(
            "The employee does not exist or is inactive.",
            exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_ValidRequest_UpdatesProfileButNotPassword()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "old.user", "old.user@example.com");
        var originalPasswordHash = user.PasswordHash;

        var request = new UpdateUserRequest
        {
            EmployeeId = OtherActiveEmployeeId,
            UserName = " new.user ",
            Email = " New.User@Example.com "
        };

        // Act
        var response = await service.UpdateAsync(user.Id, request);

        // Assert
        Assert.NotNull(response);
        Assert.Equal("new.user", user.UserName);
        Assert.Equal("new.user@example.com", user.Email);
        Assert.Equal(OtherActiveEmployeeId, user.EmployeeId);
        Assert.Equal(originalPasswordHash, user.PasswordHash);
        Assert.NotNull(user.UpdatedUtc);
        Assert.Equal(1, repository.SaveChangesCount);
    }

    [Fact]
    public async Task UpdateAsync_UnknownUser_ReturnsNull()
    {
        // Arrange
        var service = CreateService(
            out _, out _, out _);

        var request = new UpdateUserRequest
        {
            EmployeeId = ActiveEmployeeId,
            UserName = "new.user",
            Email = "new.user@example.com"
        };

        // Act
        var response = await service.UpdateAsync(
            Guid.NewGuid(), request);

        // Assert
        Assert.Null(response);
    }

    [Fact]
    public async Task UpdateAsync_EmptyId_ReturnsNull()
    {
        // Arrange
        var service = CreateService(
            out _, out _, out _);

        var request = new UpdateUserRequest
        {
            EmployeeId = ActiveEmployeeId,
            UserName = "new.user",
            Email = "new.user@example.com"
        };

        // Act
        var response = await service.UpdateAsync(Guid.Empty, request);

        // Assert
        Assert.Null(response);
    }

    [Fact]
    public async Task UpdateAsync_DuplicateUserName_ThrowsInvalidOperationException()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "first.user", "first.user@example.com");

        SeedUser(repository, "second.user", "second.user@example.com");

        var request = new UpdateUserRequest
        {
            EmployeeId = user.EmployeeId,
            UserName = "second.user",
            Email = "first.user@example.com"
        };

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UpdateAsync(user.Id, request));

        Assert.Equal("The username is already in use.", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_DuplicateEmail_ThrowsInvalidOperationException()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "first.user", "first.user@example.com");

        SeedUser(repository, "second.user", "second.user@example.com");

        var request = new UpdateUserRequest
        {
            EmployeeId = user.EmployeeId,
            UserName = "first.user",
            Email = "Second.User@Example.com"
        };

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UpdateAsync(user.Id, request));

        Assert.Equal("The email is already in use.", exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_KeepingOwnUserNameAndEmail_Succeeds()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "same.user", "same.user@example.com");

        var request = new UpdateUserRequest
        {
            EmployeeId = user.EmployeeId,
            UserName = "same.user",
            Email = "same.user@example.com"
        };

        // Act
        var response = await service.UpdateAsync(user.Id, request);

        // Assert
        Assert.NotNull(response);
        Assert.Equal("same.user", user.UserName);
        Assert.Equal("same.user@example.com", user.Email);
    }

    [Fact]
    public async Task UpdateAsync_InactiveEmployee_ThrowsArgumentException()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "user.name", "user.name@example.com");

        var request = new UpdateUserRequest
        {
            EmployeeId = Guid.NewGuid(),
            UserName = user.UserName,
            Email = user.Email
        };

        // Act and assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.UpdateAsync(user.Id, request));

        Assert.Equal(
            "The employee does not exist or is inactive.",
            exception.Message);
    }

    [Fact]
    public async Task SetStatusAsync_DeactivatesUser()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "active.user", "active.user@example.com");

        // Act
        var updated = await service.SetStatusAsync(user.Id, false);

        // Assert
        Assert.True(updated);
        Assert.False(user.IsActive);
        Assert.NotNull(user.UpdatedUtc);
        Assert.Equal(1, repository.SaveChangesCount);
    }

    [Fact]
    public async Task SetStatusAsync_ReactivatesUser()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "inactive.user", "inactive.user@example.com");
        user.IsActive = false;

        // Act
        var updated = await service.SetStatusAsync(user.Id, true);

        // Assert
        Assert.True(updated);
        Assert.True(user.IsActive);
    }

    [Fact]
    public async Task SetStatusAsync_UnknownUser_ReturnsFalse()
    {
        // Arrange
        var service = CreateService(
            out _, out _, out _);

        // Act
        var updated = await service.SetStatusAsync(
            Guid.NewGuid(), false);

        // Assert
        Assert.False(updated);
    }

    [Fact]
    public async Task SetStatusAsync_EmptyId_ReturnsFalse()
    {
        // Arrange
        var service = CreateService(
            out _, out _, out _);

        // Act
        var updated = await service.SetStatusAsync(Guid.Empty, false);

        // Assert
        Assert.False(updated);
    }

    [Fact]
    public async Task ChangePasswordAsync_ValidRequest_UpdatesHashAndRotatesSecurityStamp()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "active.user", "active.user@example.com");
        var previousSecurityStamp = user.SecurityStamp;

        var request = new ChangePasswordRequest
        {
            CurrentPassword = "SuperSecret123!",
            NewPassword = "BrandNewPass456!"
        };

        // Act
        await service.ChangePasswordAsync(user.Id, request);

        // Assert
        Assert.Equal("hash:BrandNewPass456!", user.PasswordHash);
        Assert.NotEqual(previousSecurityStamp, user.SecurityStamp);
        Assert.NotNull(user.UpdatedUtc);
        Assert.Equal(1, repository.SaveChangesCount);
    }

    [Fact]
    public async Task ChangePasswordAsync_WrongCurrentPassword_ThrowsArgumentException()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "active.user", "active.user@example.com");

        var request = new ChangePasswordRequest
        {
            CurrentPassword = "WrongPassword123!",
            NewPassword = "BrandNewPass456!"
        };

        // Act and assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.ChangePasswordAsync(user.Id, request));

        Assert.Equal(
            "The current password is incorrect.", exception.Message);
        Assert.Equal("hash:SuperSecret123!", user.PasswordHash);
    }

    [Fact]
    public async Task ChangePasswordAsync_NewPasswordMatchesCurrent_ThrowsArgumentException()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "active.user", "active.user@example.com");

        var request = new ChangePasswordRequest
        {
            CurrentPassword = "SuperSecret123!",
            NewPassword = "SuperSecret123!"
        };

        // Act and assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.ChangePasswordAsync(user.Id, request));

        Assert.Equal(
            "The new password must be different from the current password.",
            exception.Message);
    }

    [Fact]
    public async Task ChangePasswordAsync_InactiveUser_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "inactive.user", "inactive.user@example.com");
        user.IsActive = false;

        var request = new ChangePasswordRequest
        {
            CurrentPassword = "SuperSecret123!",
            NewPassword = "BrandNewPass456!"
        };

        // Act and assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.ChangePasswordAsync(user.Id, request));
    }

    [Fact]
    public async Task ChangePasswordAsync_UnknownUser_ThrowsKeyNotFoundException()
    {
        // Arrange
        var service = CreateService(
            out _, out _, out _);

        var request = new ChangePasswordRequest
        {
            CurrentPassword = "SuperSecret123!",
            NewPassword = "BrandNewPass456!"
        };

        // Act and assert
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.ChangePasswordAsync(Guid.NewGuid(), request));
    }

    [Fact]
    public async Task ChangePasswordAsync_TooShortNewPassword_ThrowsArgumentException()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "active.user", "active.user@example.com");

        var request = new ChangePasswordRequest
        {
            CurrentPassword = "SuperSecret123!",
            NewPassword = "short"
        };

        // Act and assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.ChangePasswordAsync(user.Id, request));

        Assert.Equal(
            "Password must contain between 12 and 128 characters.",
            exception.Message);
    }

    [Fact]
    public async Task LoginAsync_AfterPasswordChange_RejectsOldPasswordAndAcceptsNew()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "active.user", "active.user@example.com");

        await service.ChangePasswordAsync(
            user.Id,
            new ChangePasswordRequest
            {
                CurrentPassword = "SuperSecret123!",
                NewPassword = "BrandNewPass456!"
            });

        // Act and assert: the old password no longer works
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.LoginAsync(new LoginRequest
            {
                UserNameOrEmail = "active.user",
                Password = "SuperSecret123!"
            }));

        // The new password works
        var response = await service.LoginAsync(new LoginRequest
        {
            UserNameOrEmail = "active.user",
            Password = "BrandNewPass456!"
        });

        Assert.Equal("test-token", response.Response.AccessToken);
    }

    [Fact]
    public async Task LoginAsync_DeactivatedUser_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "inactive.user", "inactive.user@example.com");
        user.IsActive = false;

        var request = new LoginRequest
        {
            UserNameOrEmail = "inactive.user",
            Password = "SuperSecret123!"
        };

        // Act and assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.LoginAsync(request));
    }

    [Fact]
    public async Task LoginAsync_ActiveUserWithValidPassword_ReturnsAccessToken()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        SeedUser(repository, "active.user", "active.user@example.com");

        var request = new LoginRequest
        {
            UserNameOrEmail = "active.user@example.com",
            Password = "SuperSecret123!"
        };

        // Act
        var response = await service.LoginAsync(request);

        // Assert
        Assert.Equal("test-token", response.Response.AccessToken);
        Assert.Equal("Bearer", response.Response.TokenType);
    }

    [Fact]
    public async Task LoginAsync_InvalidPassword_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        SeedUser(repository, "active.user", "active.user@example.com");

        var request = new LoginRequest
        {
            UserNameOrEmail = "active.user",
            Password = "WrongPassword123!"
        };

        // Act and assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.LoginAsync(request));
    }

    [Fact]
    public async Task CreateAsync_EmployeeAlreadyHasUser_ThrowsInvalidOperationException()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        SeedUser(repository, "existing.user", "existing@example.com");

        var request = new CreateUserRequest
        {
            EmployeeId = ActiveEmployeeId,
            UserName = "another.user",
            Email = "another@example.com",
            Password = "SuperSecret123!"
        };

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateAsync(request));

        Assert.Equal(
            "The employee already has a user account.",
            exception.Message);
    }

    [Fact]
    public async Task UpdateAsync_MovingToEmployeeWithExistingAccount_ThrowsInvalidOperationException()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "first.user", "first.user@example.com");
        SeedUser(
            repository,
            "second.user",
            "second.user@example.com",
            OtherActiveEmployeeId);

        var request = new UpdateUserRequest
        {
            EmployeeId = OtherActiveEmployeeId,
            UserName = user.UserName,
            Email = user.Email
        };

        // Act and assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.UpdateAsync(user.Id, request));

        Assert.Equal(
            "The employee already has a user account.",
            exception.Message);
        Assert.Equal(ActiveEmployeeId, user.EmployeeId);
    }

    [Fact]
    public async Task LoginAsync_EmployeeIsInactive_ThrowsUnauthorizedAccessException()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        SeedUser(
            repository,
            "inactive.employee.user",
            "inactive.employee@example.com",
            Guid.NewGuid());

        var request = new LoginRequest
        {
            UserNameOrEmail = "inactive.employee.user",
            Password = "SuperSecret123!"
        };

        // Act and assert
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.LoginAsync(request));
    }

    [Fact]
    public async Task SetStatusAsync_DeactivationRotatesSecurityStamp()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "active.user", "active.user@example.com");
        var previousSecurityStamp = user.SecurityStamp;

        // Act
        await service.SetStatusAsync(user.Id, false);

        // Assert
        Assert.False(user.IsActive);
        Assert.NotEqual(previousSecurityStamp, user.SecurityStamp);
    }

    [Fact]
    public async Task UpdateAsync_ChangingEmployeeRotatesSecurityStamp()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _);

        var user = SeedUser(
            repository, "active.user", "active.user@example.com");
        var previousSecurityStamp = user.SecurityStamp;

        var request = new UpdateUserRequest
        {
            EmployeeId = OtherActiveEmployeeId,
            UserName = user.UserName,
            Email = user.Email
        };

        // Act
        await service.UpdateAsync(user.Id, request);

        // Assert
        Assert.Equal(OtherActiveEmployeeId, user.EmployeeId);
        Assert.NotEqual(previousSecurityStamp, user.SecurityStamp);
    }

    [Fact]
    public async Task LoginAsync_UsesEffectiveResolverForRolesAndPermissions()
    {
        // Arrange
        var service = CreateService(
            out var repository,
            out _,
            out _,
            out var jwtTokenService,
            out var permissionResolver);

        var user = SeedUser(
            repository, "admin.user", "admin.user@example.com");

        permissionResolver.Permissions = new EffectivePermissions(
            ["System Administrator"],
            ["data.global.read", "identity.users.manage"]);

        // Act
        await service.LoginAsync(new LoginRequest
        {
            UserNameOrEmail = "admin.user",
            Password = "SuperSecret123!"
        });

        // Assert
        Assert.Equal(user.Id, permissionResolver.LastUserId);
        Assert.NotNull(jwtTokenService.LastRoles);
        Assert.NotNull(jwtTokenService.LastPermissions);
        Assert.Equal(
            ["System Administrator"],
            jwtTokenService.LastRoles);
        Assert.Contains(
            "data.global.read",
            jwtTokenService.LastPermissions);
        Assert.Contains(
            "identity.users.manage",
            jwtTokenService.LastPermissions);
    }

    [Fact]
    public async Task RefreshSession_RotatesTheCookieCredentialWithoutExtendingIdleTime()
    {
        await using var db = CreateSessionDb();
        var (sessions, user, clock) = CreateSessionService(db);
        var initial = await sessions.CreateAsync(user, default);
        var sessionId = initial.Response.SessionId;
        var stored = await db.UserSessions.AsNoTracking().SingleAsync();
        Assert.Equal(32, stored.RefreshTokenHash.Length);

        clock.Advance(TimeSpan.FromMinutes(14));
        var (renewed, retry) = await sessions.RefreshAsync(initial.RefreshToken, sessionId, default);
        Assert.False(retry);
        Assert.NotNull(renewed);
        Assert.NotEqual(initial.RefreshToken, renewed.RefreshToken);
        Assert.Equal(initial.Response.IdleExpiresAtUtc, renewed.Response.IdleExpiresAtUtc);
        Assert.Equal(initial.Response.SessionExpiresAtUtc, renewed.Response.SessionExpiresAtUtc);
        Assert.Equal((null, true), await sessions.RefreshAsync(initial.RefreshToken, sessionId, default));
        Assert.Equal((null, false), await sessions.RefreshAsync(renewed.RefreshToken, Guid.NewGuid(), default));

        clock.Advance(TimeSpan.FromMinutes(16));
        Assert.False(await sessions.IsActiveAsync(sessionId, user.Id, user.SecurityStamp, default));
        Assert.Equal((null, false), await sessions.RefreshAsync(renewed.RefreshToken, sessionId, default));
    }

    [Fact]
    public async Task RecordSessionActivity_ExtendsIdleTimeOnlyUntilTheAbsoluteDeadline()
    {
        await using var db = CreateSessionDb();
        var (sessions, user, clock) = CreateSessionService(db);
        var login = await sessions.CreateAsync(user, default);
        var sessionId = login.Response.SessionId;

        DateTimeOffset? deadline = null;
        for (var interval = 0; interval < 23; interval++)
        {
            clock.Advance(TimeSpan.FromMinutes(20));
            deadline = await sessions.RecordActivityAsync(sessionId, user.Id, user.SecurityStamp, default);
            Assert.NotNull(deadline);
        }
        Assert.Equal(login.Response.SessionExpiresAtUtc, deadline);

        clock.Advance(TimeSpan.FromMinutes(20));
        Assert.Null(await sessions.RecordActivityAsync(sessionId, user.Id, user.SecurityStamp, default));
        Assert.Equal((null, false), await sessions.RefreshAsync(login.RefreshToken, sessionId, default));
    }

    [Fact]
    public async Task RefreshSession_RejectsRevocationAndChangedSecurityStamp()
    {
        await using var db = CreateSessionDb();
        var (sessions, user, _) = CreateSessionService(db);
        var signedOut = await sessions.CreateAsync(user, default);
        var invalidated = await sessions.CreateAsync(user, default);

        Assert.True(await sessions.RevokeByRefreshTokenAsync(
            signedOut.RefreshToken, signedOut.Response.SessionId, default));
        Assert.False(await sessions.IsActiveAsync(
            signedOut.Response.SessionId, user.Id, user.SecurityStamp, default));
        Assert.Equal((null, false), await sessions.RefreshAsync(signedOut.RefreshToken, null, default));

        user.InvalidateSessions();
        Assert.Equal((null, false), await sessions.RefreshAsync(invalidated.RefreshToken, null, default));
    }

    [Fact]
    public async Task UpdateSession_RejectsAStaleVersion()
    {
        await using var db = CreateSessionDb();
        var (sessions, user, clock) = CreateSessionService(db);
        var login = await sessions.CreateAsync(user, default);
        var repository = new UserSessionRepository(db);
        var id = login.Response.SessionId;
        var first = (await repository.FindAsync(id, default))!;
        var second = (await repository.FindAsync(id, default))!;
        var originalVersion = first.Version;

        first.RotateRefreshToken(new byte[32], clock.GetUtcNow());
        second.Revoke(clock.GetUtcNow());
        Assert.True(await repository.TryUpdateAsync(first, originalVersion, default));
        Assert.False(await repository.TryUpdateAsync(second, originalVersion, default));
        Assert.Null((await repository.FindAsync(id, default))!.RevokedAtUtc);
    }

    private static IdentityDbContext CreateSessionDb() => new(
        new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static (UserSessionService Service, User User, SessionTestClock Clock) CreateSessionService(
        IdentityDbContext db)
    {
        var users = new FakeUserRepository();
        var user = SeedUser(users, "session.user", "session.user@example.com");
        var clock = new SessionTestClock();
        return (new UserSessionService(new UserSessionRepository(db), users,
            new FakeEmployeeAccountLookup(ActiveEmployeeId), new FakeEffectivePermissionResolver(),
            new FakeJwtTokenService(), clock), user, clock);
    }

    private sealed class SessionTestClock : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan duration) => now = now.Add(duration);
    }

    private static UserService CreateService(
        out FakeUserRepository userRepository,
        out FakePasswordHashingService passwordHashingService,
        out FakeEmployeeAccountLookup employeeAccountLookup)
    {
        return CreateService(
            out userRepository,
            out passwordHashingService,
            out employeeAccountLookup,
            out _,
            out _);
    }

    private static UserService CreateService(
        out FakeUserRepository userRepository,
        out FakePasswordHashingService passwordHashingService,
        out FakeEmployeeAccountLookup employeeAccountLookup,
        out FakeJwtTokenService jwtTokenService,
        out FakeEffectivePermissionResolver permissionResolver)
    {
        userRepository = new FakeUserRepository();
        passwordHashingService = new FakePasswordHashingService();
        employeeAccountLookup = new FakeEmployeeAccountLookup(
            ActiveEmployeeId, OtherActiveEmployeeId);
        jwtTokenService = new FakeJwtTokenService();
        permissionResolver = new FakeEffectivePermissionResolver();

        return new UserService(
            userRepository,
            employeeAccountLookup,
            passwordHashingService,
            new UserSessionService(new LoginSessionRepository(), userRepository,
                employeeAccountLookup, permissionResolver, jwtTokenService, TimeProvider.System));
    }

    private static User SeedUser(
        FakeUserRepository repository,
        string userName,
        string email,
        Guid? employeeId = null)
    {
        var user = new User
        {
            EmployeeId = employeeId ?? ActiveEmployeeId,
            UserName = userName,
            Email = email,
            PasswordHash = "hash:SuperSecret123!",
            IsActive = true
        };

        repository.Users.Add(user);

        return user;
    }

    private sealed class FakeUserRepository : IUserRepository
    {
        public List<User> Users { get; } = [];

        public int SaveChangesCount { get; private set; }

        public Task<bool> UserNameExistsAsync(
            string userName,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Users.Any(user => string.Equals(
                    user.UserName, userName,
                    StringComparison.OrdinalIgnoreCase)));
        }

        public Task<bool> EmailExistsAsync(
            string email,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Users.Any(user => string.Equals(
                    user.Email, email,
                    StringComparison.OrdinalIgnoreCase)));
        }

        public Task<bool> UserNameExistsForOtherUserAsync(
            string userName,
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Users.Any(user =>
                    user.Id != userId &&
                    string.Equals(
                        user.UserName, userName,
                        StringComparison.OrdinalIgnoreCase)));
        }

        public Task<bool> EmailExistsForOtherUserAsync(
            string email,
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Users.Any(user =>
                    user.Id != userId &&
                    string.Equals(
                        user.Email, email,
                        StringComparison.OrdinalIgnoreCase)));
        }

        public Task<bool> EmployeeHasUserAsync(
            Guid employeeId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Users.Any(user => user.EmployeeId == employeeId));
        }

        public Task<bool> EmployeeHasUserForOtherUserAsync(
            Guid employeeId,
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Users.Any(user =>
                    user.EmployeeId == employeeId &&
                    user.Id != userId));
        }

        public Task AddAsync(
            User user,
            CancellationToken cancellationToken = default)
        {
            Users.Add(user);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            SaveChangesCount++;
            return Task.CompletedTask;
        }

        public Task<User?> FindByUserNameOrEmailAsync(
            string userNameOrEmail,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Users.FirstOrDefault(user =>
                    string.Equals(
                        user.UserName, userNameOrEmail,
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(
                        user.Email, userNameOrEmail,
                        StringComparison.OrdinalIgnoreCase)));
        }

        public Task<User?> FindByIdAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                Users.FirstOrDefault(user => user.Id == userId));
        }

        public Task<IReadOnlyCollection<User>> GetAllAsync(
            CancellationToken cancellationToken = default)
        {
            IReadOnlyCollection<User> users = Users
                .OrderBy(user => user.UserName)
                .ToArray();

            return Task.FromResult(users);
        }
    }

    private sealed class FakeEmployeeAccountLookup(
        params Guid[] activeEmployeeIds) : IEmployeeAccountLookup
    {
        private static readonly Guid DepartmentId = Guid.NewGuid();

        private readonly HashSet<Guid> _activeEmployeeIds =
            [.. activeEmployeeIds];

        public Task<bool> IsActiveEmployeeAsync(
            Guid employeeId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                _activeEmployeeIds.Contains(employeeId));
        }

        public Task<Guid?> GetActiveDepartmentIdAsync(
            Guid employeeId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                _activeEmployeeIds.Contains(employeeId)
                    ? (Guid?)DepartmentId
                    : null);
        }
    }

    private sealed class FakePasswordHashingService
        : IPasswordHashingService
    {
        public string HashPassword(string password)
        {
            return $"hash:{password}";
        }

        public bool VerifyPassword(string passwordHash, string password)
        {
            return passwordHash == HashPassword(password);
        }
    }

    private sealed class FakeJwtTokenService : IJwtTokenService
    {
        public IReadOnlyCollection<string>? LastRoles { get; private set; }

        public IReadOnlyCollection<string>? LastPermissions { get; private set; }

        public JwtAccessToken GenerateAccessToken(
            User user,
            IReadOnlyCollection<string> roles,
            IReadOnlyCollection<string> permissions,
            Guid? sessionId = null,
            DateTimeOffset? maximumExpiresAtUtc = null)
        {
            LastRoles = roles.ToArray();
            LastPermissions = permissions.ToArray();

            return new JwtAccessToken
            {
                AccessToken = "test-token",
                ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(15)
            };
        }
    }

    private sealed class LoginSessionRepository : IUserSessionRepository
    {
        public Task AddAsync(UserSession session, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<UserSession?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> IsActiveAsync(
            Guid id, Guid userId, string? securityStamp, DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> TryUpdateAsync(UserSession session, Guid originalVersion, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class FakeEffectivePermissionResolver
        : IEffectivePermissionResolver
    {
        public EffectivePermissions Permissions { get; set; } =
            new([], []);

        public Guid? LastUserId { get; private set; }

        public Task<EffectivePermissions> ResolveForUserAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            LastUserId = userId;

            return Task.FromResult(Permissions);
        }
    }

    private sealed class FakeUserRoleRepository : IUserRoleRepository
    {
        public Task<bool> UserExistsAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task<bool> RoleExistsAsync(
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task<bool> AssignmentExistsAsync(
            Guid userId,
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task<IReadOnlyCollection<Guid>>
            GetExistingRoleIdsAsync(
                IReadOnlyCollection<Guid> roleIds,
                CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<Guid>>([]);
        }

        public Task<IReadOnlyCollection<Guid>>
            GetAssignedRoleIdsAsync(
                Guid userId,
                CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<Guid>>([]);
        }

        public Task AddAsync(
            UserRole userRole,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task AddRangeAsync(
            IReadOnlyCollection<UserRole> userRoles,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<bool> RemoveAsync(
            Guid userId,
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task RemoveRangeAsync(
            Guid userId,
            IReadOnlyCollection<Guid> roleIds,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task RemoveAllForUserAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<IReadOnlyCollection<Role>> GetRolesForUserAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<Role>>([]);
        }

        public Task<IReadOnlyCollection<User>> GetUsersForRoleAsync(
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<User>>([]);
        }

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken = default)
        {
            return operation(cancellationToken);
        }

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class FakeRolePermissionRepository
        : IRolePermissionRepository
    {
        public Task<bool> RoleExistsAsync(
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task<bool> PermissionExistsAsync(
            Guid permissionId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task<IReadOnlyCollection<Guid>>
            GetExistingPermissionIdsAsync(
                IReadOnlyCollection<Guid> permissionIds,
                CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<Guid>>([]);
        }

        public Task<IReadOnlyCollection<Guid>>
            GetAssignedPermissionIdsAsync(
                Guid roleId,
                CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<Guid>>([]);
        }

        public Task AddRangeAsync(
            IReadOnlyCollection<RolePermission> rolePermissions,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task RemoveRangeAsync(
            Guid roleId,
            IReadOnlyCollection<Guid> permissionIds,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task RemoveAllForRoleAsync(
            Guid roleId,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<bool> RemoveAsync(
            Guid roleId,
            Guid permissionId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task<IReadOnlyCollection<Permission>>
            GetPermissionsForRoleAsync(
                Guid roleId,
                CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<Permission>>([]);
        }

        public Task<IReadOnlyCollection<Role>>
            GetRolesForPermissionAsync(
                Guid permissionId,
                CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<Role>>([]);
        }

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken = default)
        {
            return operation(cancellationToken);
        }

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }
}
