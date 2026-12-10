using Identity.Application.DTOs.Users;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class UserService(
    IUserRepository userRepository,
    IEmployeeAccountLookup employeeAccountLookup,
    IPasswordHashingService passwordHashingService,
    IJwtTokenService jwtTokenService,
    IUserRoleRepository userRoleRepository,
    IRolePermissionRepository rolePermissionRepository)
    : IUserService
{
    public async Task<IReadOnlyCollection<UserResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var users = await userRepository.GetAllAsync(cancellationToken);

        return users.Select(MapToResponse).ToArray();
    }

    public async Task<UserResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
            return null;

        var user = await userRepository.FindByIdAsync(
            id, cancellationToken);

        return user is null ? null : MapToResponse(user);
    }

    public async Task<UserResponse> CreateAsync(
        CreateUserRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        ValidateIdentityFields(
            request.EmployeeId, request.UserName, request.Email);

        ValidatePassword(request.Password);

        var userName = request.UserName.Trim();
        var email = request.Email.Trim().ToLowerInvariant();

        if (!await employeeAccountLookup.IsActiveEmployeeAsync(
                request.EmployeeId, cancellationToken))
        {
            throw new InvalidOperationException(
                "The employee does not exist or is inactive.");
        }

        if (await userRepository.UserNameExistsAsync(
                userName, cancellationToken))
        {
            throw new InvalidOperationException(
                "The username is already in use.");
        }

        if (await userRepository.EmailExistsAsync(
                email, cancellationToken))
        {
            throw new InvalidOperationException(
                "The email is already in use.");
        }

        if (await userRepository.EmployeeHasUserAsync(
                request.EmployeeId, cancellationToken))
        {
            throw new InvalidOperationException(
                "The employee already has a user account.");
        }

        var user = new User
        {
            EmployeeId = request.EmployeeId,
            UserName = userName,
            Email = email,
            PasswordHash = passwordHashingService.HashPassword(
                request.Password),
            IsActive = true,
            CreatedUtc = DateTimeOffset.UtcNow
        };

        await userRepository.AddAsync(user, cancellationToken);
        await userRepository.SaveChangesAsync(cancellationToken);

        return MapToResponse(user);
    }

    public async Task<UserResponse?> UpdateAsync(
        Guid id,
        UpdateUserRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (id == Guid.Empty)
            return null;

        ValidateIdentityFields(
            request.EmployeeId, request.UserName, request.Email);

        var user = await userRepository.FindByIdAsync(
            id, cancellationToken);

        if (user is null)
            return null;

        var userName = request.UserName.Trim();
        var email = request.Email.Trim().ToLowerInvariant();

        if (request.EmployeeId != user.EmployeeId &&
            !await employeeAccountLookup.IsActiveEmployeeAsync(
                request.EmployeeId, cancellationToken))
        {
            throw new ArgumentException(
                "The employee does not exist or is inactive.");
        }

        if (await userRepository.UserNameExistsForOtherUserAsync(
                userName, id, cancellationToken))
        {
            throw new InvalidOperationException(
                "The username is already in use.");
        }

        if (await userRepository.EmailExistsForOtherUserAsync(
                email, id, cancellationToken))
        {
            throw new InvalidOperationException(
                "The email is already in use.");
        }

        if (request.EmployeeId != user.EmployeeId &&
            await userRepository.EmployeeHasUserForOtherUserAsync(
                request.EmployeeId, id, cancellationToken))
        {
            throw new InvalidOperationException(
                "The employee already has a user account.");
        }

        user.ChangeEmployee(request.EmployeeId);
        user.UserName = userName;
        user.Email = email;
        user.UpdatedUtc = DateTimeOffset.UtcNow;

        await userRepository.SaveChangesAsync(cancellationToken);

        return MapToResponse(user);
    }

    public async Task<bool> SetStatusAsync(
        Guid id,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
            return false;

        var user = await userRepository.FindByIdAsync(
            id, cancellationToken);

        if (user is null)
            return false;

        user.SetActive(isActive);

        await userRepository.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (userId == Guid.Empty)
            throw new ArgumentException(
                "User ID cannot be empty.", nameof(userId));

        if (string.IsNullOrWhiteSpace(request.CurrentPassword))
            throw new ArgumentException("Current password is required.");

        ValidatePassword(request.NewPassword);

        var user = await userRepository.FindByIdAsync(
            userId, cancellationToken);

        if (user is null)
            throw new KeyNotFoundException("The user no longer exists.");

        if (!user.IsActive)
            throw new UnauthorizedAccessException("The account is inactive.");

        if (!passwordHashingService.VerifyPassword(
                user.PasswordHash, request.CurrentPassword))
        {
            throw new ArgumentException("The current password is incorrect.");
        }

        if (passwordHashingService.VerifyPassword(
                user.PasswordHash, request.NewPassword))
        {
            throw new ArgumentException(
                "The new password must be different from the current password.");
        }

        user.ChangePassword(
            passwordHashingService.HashPassword(request.NewPassword));

        await userRepository.SaveChangesAsync(cancellationToken);
    }

    public async Task<LoginResponse> LoginAsync(
    LoginRequest request,
    CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.UserNameOrEmail) ||
            string.IsNullOrEmpty(request.Password))
        {
            throw new UnauthorizedAccessException("Invalid username/email or password.");
        }

        var userNameOrEmail = request.UserNameOrEmail.Trim();

        var user = await userRepository.FindByUserNameOrEmailAsync(
            userNameOrEmail,
            cancellationToken);

        if (user is null ||
            !user.IsActive ||
            !passwordHashingService.VerifyPassword(
                user.PasswordHash,
                request.Password) ||
            !await employeeAccountLookup.IsActiveEmployeeAsync(
                user.EmployeeId, cancellationToken))
        {
            throw new UnauthorizedAccessException(
                "Invalid username/email or password.");
        }

        var roles = await userRoleRepository.GetRolesForUserAsync(
        user.Id,
        cancellationToken);

        var roleNames = roles
            .Select(role => role.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var permissionCodes = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var role in roles)
        {
            var permissions =
                await rolePermissionRepository.GetPermissionsForRoleAsync(
                    role.Id,
                    cancellationToken);

            foreach (var permission in permissions)
            {
                permissionCodes.Add(permission.Code);
            }
        }

        var accessToken = jwtTokenService.GenerateAccessToken(
            user,
            roleNames,
            permissionCodes.ToArray());

        return new LoginResponse
        {
            Id = user.Id,
            EmployeeId = user.EmployeeId,
            UserName = user.UserName,
            Email = user.Email,
            AccessToken = accessToken.AccessToken,
            TokenType = "Bearer",
            ExpiresAtUtc = accessToken.ExpiresAtUtc
        };
    }

    private static void ValidateIdentityFields(
        Guid employeeId,
        string userName,
        string email)
    {
        if (employeeId == Guid.Empty)
            throw new ArgumentException("Employee is required.");

        if (string.IsNullOrWhiteSpace(userName))
            throw new ArgumentException("Username is required.");

        if (string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("Email is required.");
    }

    private static void ValidatePassword(string password)
    {
        if (string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("Password is required.");

        if (password.Length < 12 || password.Length > 128)
            throw new ArgumentException(
                "Password must contain between 12 and 128 characters.");
    }

    private static UserResponse MapToResponse(User user)
    {
        return new UserResponse
        {
            Id = user.Id,
            EmployeeId = user.EmployeeId,
            UserName = user.UserName,
            Email = user.Email,
            IsActive = user.IsActive,
            CreatedUtc = user.CreatedUtc
        };
    }
}
