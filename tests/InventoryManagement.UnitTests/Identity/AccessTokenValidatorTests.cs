using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Identity.Infrastructure.Security;

namespace InventoryManagement.UnitTests.Identity;

public class AccessTokenValidatorTests
{
    private static readonly Guid ActiveEmployeeId = Guid.NewGuid();

    [Fact]
    public async Task ValidateAsync_ValidAccountAndStamp_ReturnsNull()
    {
        // Arrange
        var (validator, user, _) = CreateValidator();

        // Act
        var failure = await validator.ValidateAsync(
            user.Id, user.SecurityStamp, "token-id");

        // Assert
        Assert.Null(failure);
    }

    [Fact]
    public async Task ValidateAsync_UnknownUser_ReturnsFailure()
    {
        // Arrange
        var (validator, _, _) = CreateValidator();

        // Act
        var failure = await validator.ValidateAsync(
            Guid.NewGuid(), "stamp", "token-id");

        // Assert
        Assert.Equal(
            "The account is inactive or no longer exists.",
            failure);
    }

    [Fact]
    public async Task ValidateAsync_InactiveUser_ReturnsFailure()
    {
        // Arrange
        var (validator, user, _) = CreateValidator();
        user.IsActive = false;

        // Act
        var failure = await validator.ValidateAsync(
            user.Id, user.SecurityStamp, "token-id");

        // Assert
        Assert.Equal(
            "The account is inactive or no longer exists.",
            failure);
    }

    [Fact]
    public async Task ValidateAsync_InactiveEmployee_ReturnsFailure()
    {
        // Arrange
        var (validator, user, employeeLookup) = CreateValidator();
        employeeLookup.ActiveEmployeeIds.Clear();

        // Act
        var failure = await validator.ValidateAsync(
            user.Id, user.SecurityStamp, "token-id");

        // Assert
        Assert.Equal("The employee account is inactive.", failure);
    }

    [Fact]
    public async Task ValidateAsync_StaleSecurityStamp_ReturnsFailure()
    {
        // Arrange
        var (validator, user, _) = CreateValidator();

        // Act
        var failure = await validator.ValidateAsync(
            user.Id, "an-old-stamp", "token-id");

        // Assert
        Assert.Equal(
            "The access token is no longer valid. Please sign in again.",
            failure);
    }

    [Fact]
    public async Task ValidateAsync_MissingSecurityStamp_ReturnsFailure()
    {
        // Arrange
        var (validator, user, _) = CreateValidator();

        // Act
        var failure = await validator.ValidateAsync(
            user.Id, null, "token-id");

        // Assert
        Assert.Equal(
            "The access token is no longer valid. Please sign in again.",
            failure);
    }

    [Fact]
    public async Task ValidateAsync_MissingTokenId_ReturnsFailure()
    {
        // Arrange
        var (validator, user, _) = CreateValidator();

        // Act
        var failure = await validator.ValidateAsync(
            user.Id, user.SecurityStamp, null);

        // Assert
        Assert.Equal("Token ID is missing.", failure);
    }

    [Fact]
    public async Task ValidateAsync_RevokedToken_ReturnsFailure()
    {
        // Arrange
        var (validator, user, _) = CreateValidator();

        var revokedTokenRepository =
            new FakeRevokedTokenRepository();

        var service = new AccessTokenValidator(
            new FakeUserRepository(user),
            new FakeEmployeeAccountLookup(ActiveEmployeeId),
            revokedTokenRepository);

        revokedTokenRepository.RevokedTokenIds.Add("token-id");

        // Act
        var failure = await service.ValidateAsync(
            user.Id, user.SecurityStamp, "token-id");

        // Assert
        Assert.Equal("The access token has been revoked.", failure);
    }

    private static (
        AccessTokenValidator Validator,
        User User,
        FakeEmployeeAccountLookup EmployeeLookup)
        CreateValidator()
    {
        var user = new User
        {
            EmployeeId = ActiveEmployeeId,
            UserName = "jane.doe",
            Email = "jane.doe@example.com",
            PasswordHash = "hash"
        };

        var employeeLookup =
            new FakeEmployeeAccountLookup(ActiveEmployeeId);

        var validator = new AccessTokenValidator(
            new FakeUserRepository(user),
            employeeLookup,
            new FakeRevokedTokenRepository());

        return (validator, user, employeeLookup);
    }

    private sealed class FakeUserRepository(User user) : IUserRepository
    {
        private readonly User? _user = user;

        public Task<bool> UserNameExistsAsync(
            string userName,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                _user is not null && _user.UserName == userName);
        }

        public Task<bool> EmailExistsAsync(
            string email,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                _user is not null && _user.Email == email);
        }

        public Task<bool> UserNameExistsForOtherUserAsync(
            string userName,
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                _user is not null &&
                _user.Id != userId &&
                _user.UserName == userName);
        }

        public Task<bool> EmailExistsForOtherUserAsync(
            string email,
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                _user is not null &&
                _user.Id != userId &&
                _user.Email == email);
        }

        public Task<bool> EmployeeHasUserAsync(
            Guid employeeId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                _user is not null && _user.EmployeeId == employeeId);
        }

        public Task<bool> EmployeeHasUserForOtherUserAsync(
            Guid employeeId,
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                _user is not null &&
                _user.EmployeeId == employeeId &&
                _user.Id != userId);
        }

        public Task AddAsync(
            User user,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<User?> FindByUserNameOrEmailAsync(
            string userNameOrEmail,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_user);
        }

        public Task<User?> FindByIdAsync(
            Guid userId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(
                _user is not null && _user.Id == userId ? _user : null);
        }

        public Task<IReadOnlyCollection<User>> GetAllAsync(
            CancellationToken cancellationToken = default)
        {
            IReadOnlyCollection<User> users =
                _user is null ? [] : [_user];

            return Task.FromResult(users);
        }
    }

    private sealed class FakeEmployeeAccountLookup(
        params Guid[] activeEmployeeIds) : IEmployeeAccountLookup
    {
        private static readonly Guid DepartmentId = Guid.NewGuid();

        public HashSet<Guid> ActiveEmployeeIds { get; } =
            [.. activeEmployeeIds];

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
            return Task.FromResult(
                ActiveEmployeeIds.Contains(employeeId)
                    ? (Guid?)DepartmentId
                    : null);
        }
    }

    private sealed class FakeRevokedTokenRepository
        : IRevokedTokenRepository
    {
        public HashSet<string> RevokedTokenIds { get; } = [];

        public Task<bool> IsRevokedAsync(
            string tokenId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(RevokedTokenIds.Contains(tokenId));
        }

        public Task RevokeAsync(
            string tokenId,
            DateTimeOffset expiresAtUtc,
            CancellationToken cancellationToken = default)
        {
            RevokedTokenIds.Add(tokenId);
            return Task.CompletedTask;
        }
    }
}
