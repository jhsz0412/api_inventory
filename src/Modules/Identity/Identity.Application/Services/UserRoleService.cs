using BuildingBlocks.Application.Notifications;
using Identity.Application.DTOs.Roles;
using Identity.Application.DTOs.Users;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services.UserRoles;

public sealed class UserRoleService(
    IUserRoleRepository repository,
    ISessionInvalidator sessionInvalidator,
    ISystemNotificationSink? notificationSink = null) : IUserRoleService
{
    public async Task<IReadOnlyCollection<RoleResponse>> AssignRoleAsync(
        Guid userId,
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        EnsureUserId(userId);
        EnsureRoleId(roleId);

        await EnsureUserExistsAsync(userId, cancellationToken);
        await EnsureRoleExistsAsync(roleId, cancellationToken);

        if (await repository.AssignmentExistsAsync(
                userId, roleId, cancellationToken))
        {
            throw new InvalidOperationException(
                "This role is already assigned to the user.");
        }

        await repository.ExecuteInTransactionAsync(
            async transactionToken =>
            {
                await repository.AddAsync(
                    new UserRole
                    {
                        UserId = userId,
                        RoleId = roleId,
                        AssignedUtc = DateTimeOffset.UtcNow
                    },
                    transactionToken);

                await repository.SaveChangesAsync(transactionToken);

                await sessionInvalidator.InvalidateUserAsync(
                    userId,
                    transactionToken);

                return true;
            },
            cancellationToken);

        await NotifyRoleChangedAsync(
            userId, roleId, "A role was assigned to a user account.",
            cancellationToken);

        return await GetRolesForUserAsync(userId, cancellationToken);
    }

    public async Task<IReadOnlyCollection<RoleResponse>> RemoveRoleAsync(
        Guid userId,
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        EnsureUserId(userId);
        EnsureRoleId(roleId);

        await EnsureUserExistsAsync(userId, cancellationToken);
        await EnsureRoleExistsAsync(roleId, cancellationToken);

        var removed = await repository.ExecuteInTransactionAsync(
            async transactionToken =>
            {
                if (!await repository.RemoveAsync(
                        userId, roleId, transactionToken))
                {
                    return false;
                }

                await repository.SaveChangesAsync(transactionToken);

                await sessionInvalidator.InvalidateUserAsync(
                    userId,
                    transactionToken);

                return true;
            },
            cancellationToken);

        if (!removed)
        {
            throw new KeyNotFoundException(
                "This role is not assigned to the user.");
        }

        await NotifyRoleChangedAsync(
            userId, roleId, "A role was removed from a user account.",
            cancellationToken);

        return await GetRolesForUserAsync(userId, cancellationToken);
    }

    public async Task<IReadOnlyCollection<RoleResponse>> ReplaceRolesAsync(
        Guid userId,
        IReadOnlyCollection<Guid> roleIds,
        CancellationToken cancellationToken = default)
    {
        EnsureUserId(userId);

        var normalizedIds = NormalizeRoleIds(roleIds);

        await EnsureUserExistsAsync(userId, cancellationToken);

        if (normalizedIds.Length > 0)
        {
            await EnsureRolesExistAsync(
                normalizedIds, cancellationToken);
        }

        var rolesChanged = false;

        await repository.ExecuteInTransactionAsync(
            async transactionToken =>
            {
                var assignedIds =
                    await repository.GetAssignedRoleIdsAsync(
                        userId, transactionToken);

                var roleIdsToAdd = normalizedIds
                    .Except(assignedIds)
                    .ToArray();

                var roleIdsToRemove = assignedIds
                    .Except(normalizedIds)
                    .ToArray();

                if (roleIdsToRemove.Length > 0)
                {
                    await repository.RemoveRangeAsync(
                        userId, roleIdsToRemove, transactionToken);
                }

                if (roleIdsToAdd.Length > 0)
                {
                    await repository.AddRangeAsync(
                        CreateAssignments(userId, roleIdsToAdd),
                        transactionToken);
                }

                if (roleIdsToRemove.Length > 0 ||
                    roleIdsToAdd.Length > 0)
                {
                    rolesChanged = true;

                    await repository.SaveChangesAsync(
                        transactionToken);

                    await sessionInvalidator.InvalidateUserAsync(
                        userId,
                        transactionToken);
                }

                return true;
            },
            cancellationToken);

        if (rolesChanged)
        {
            await NotifyRoleChangedAsync(
                userId, null, "User role assignments were updated.",
                cancellationToken);
        }

        return await GetRolesForUserAsync(userId, cancellationToken);
    }

    private async Task NotifyRoleChangedAsync(
        Guid userId,
        Guid? roleId,
        string summary,
        CancellationToken cancellationToken)
    {
        if (notificationSink is null)
            return;

        try
        {
            await notificationSink.NotifyAsync(
                new SystemNotification(
                    SystemNotificationKind.RolePermissionChanged,
                    Guid.NewGuid(),
                    summary,
                    "/organization/users",
                    TargetUserId: userId,
                    RoleId: roleId),
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Notification delivery is best effort after the change commits.
        }
    }

    public async Task<IReadOnlyCollection<RoleResponse>> GetRolesForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        EnsureUserId(userId);

        await EnsureUserExistsAsync(userId, cancellationToken);

        var roles = await repository.GetRolesForUserAsync(
            userId, cancellationToken);

        return roles.Select(MapToResponse).ToArray();
    }

    public async Task<IReadOnlyCollection<UserResponse>> GetUsersForRoleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        EnsureRoleId(roleId);

        await EnsureRoleExistsAsync(roleId, cancellationToken);

        var users = await repository.GetUsersForRoleAsync(
            roleId, cancellationToken);

        return users.Select(MapToResponse).ToArray();
    }

    private static UserRole[] CreateAssignments(
        Guid userId,
        IReadOnlyCollection<Guid> roleIds)
    {
        var assignedUtc = DateTimeOffset.UtcNow;

        return roleIds.Select(roleId => new UserRole
        {
            UserId = userId,
            RoleId = roleId,
            AssignedUtc = assignedUtc
        }).ToArray();
    }

    private static void EnsureUserId(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException(
                "User ID is required.", nameof(userId));
        }
    }

    private static void EnsureRoleId(Guid roleId)
    {
        if (roleId == Guid.Empty)
        {
            throw new ArgumentException(
                "Role ID is required.", nameof(roleId));
        }
    }

    private static Guid[] NormalizeRoleIds(
        IReadOnlyCollection<Guid> roleIds)
    {
        ArgumentNullException.ThrowIfNull(roleIds);

        if (roleIds.Any(roleId => roleId == Guid.Empty))
        {
            throw new ArgumentException(
                "Role IDs cannot contain an empty value.",
                nameof(roleIds));
        }

        return roleIds.Distinct().ToArray();
    }

    private async Task EnsureUserExistsAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        if (!await repository.UserExistsAsync(
                userId, cancellationToken))
        {
            throw new KeyNotFoundException("User was not found.");
        }
    }

    private async Task EnsureRoleExistsAsync(
        Guid roleId,
        CancellationToken cancellationToken)
    {
        if (!await repository.RoleExistsAsync(
                roleId, cancellationToken))
        {
            throw new KeyNotFoundException("Role was not found.");
        }
    }

    private async Task EnsureRolesExistAsync(
        IReadOnlyCollection<Guid> roleIds,
        CancellationToken cancellationToken)
    {
        var existingIds = await repository.GetExistingRoleIdsAsync(
            roleIds, cancellationToken);

        var existingIdSet = existingIds.ToHashSet();

        var missingIds = roleIds
            .Where(roleId => !existingIdSet.Contains(roleId))
            .OrderBy(roleId => roleId)
            .ToArray();

        if (missingIds.Length > 0)
        {
            throw new KeyNotFoundException(
                "One or more roles were not found: " +
                string.Join(", ", missingIds.Select(id => $"'{id}'")) +
                ".");
        }
    }

    private static RoleResponse MapToResponse(Role role)
    {
        return new RoleResponse
        {
            Id = role.Id,
            Name = role.Name,
            Description = role.Description,
            CreatedUtc = role.CreatedUtc
        };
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
