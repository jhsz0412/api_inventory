using BuildingBlocks.Application.Notifications;
using Identity.Application.DTOs.Permissions;
using Identity.Application.DTOs.Roles;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class RolePermissionService(
    IRolePermissionRepository rolePermissionRepository,
    ISessionInvalidator sessionInvalidator,
    ISystemNotificationSink? notificationSink = null)
    : IRolePermissionService
{
    public async Task<IReadOnlyCollection<PermissionResponse>>
        AssignPermissionsAsync(
            Guid roleId,
            IReadOnlyCollection<Guid> permissionIds,
            CancellationToken cancellationToken = default)
    {
        EnsureRoleId(roleId);

        var normalizedIds = NormalizePermissionIds(permissionIds);

        await EnsureRoleExistsAsync(roleId, cancellationToken);

        if (normalizedIds.Length == 0)
        {
            return await GetPermissionsAsync(roleId, cancellationToken);
        }

        await EnsurePermissionsExistAsync(
            normalizedIds, cancellationToken);

        var permissionsChanged = false;

        await rolePermissionRepository.ExecuteInTransactionAsync(
            async transactionToken =>
            {
                var assignedIds =
                    await rolePermissionRepository
                        .GetAssignedPermissionIdsAsync(
                            roleId, transactionToken);

                var newIds = normalizedIds
                    .Except(assignedIds)
                    .ToArray();

                if (newIds.Length > 0)
                {
                    permissionsChanged = true;

                    await rolePermissionRepository.AddRangeAsync(
                        CreateAssignments(roleId, newIds),
                        transactionToken);

                    await rolePermissionRepository.SaveChangesAsync(
                        transactionToken);

                    await sessionInvalidator.InvalidateForRoleAsync(
                        roleId,
                        transactionToken);
                }

                return true;
            },
            cancellationToken);

        if (permissionsChanged)
        {
            await NotifyRoleChangedAsync(
                roleId, "Permissions were added to a role.",
                cancellationToken);
        }

        return await GetPermissionsAsync(roleId, cancellationToken);
    }

    public async Task<IReadOnlyCollection<PermissionResponse>>
        ReplacePermissionsAsync(
            Guid roleId,
            IReadOnlyCollection<Guid> permissionIds,
            CancellationToken cancellationToken = default)
    {
        EnsureRoleId(roleId);

        var normalizedIds = NormalizePermissionIds(permissionIds);

        await EnsureRoleExistsAsync(roleId, cancellationToken);

        if (normalizedIds.Length > 0)
        {
            await EnsurePermissionsExistAsync(
                normalizedIds, cancellationToken);
        }

                var permissionsChanged = false;

        await rolePermissionRepository.ExecuteInTransactionAsync(
            async transactionToken =>
            {
                var assignedIds =
                    await rolePermissionRepository
                        .GetAssignedPermissionIdsAsync(
                            roleId, transactionToken);

                var permissionIdsToAdd = normalizedIds
                    .Except(assignedIds)
                    .ToArray();

                var permissionIdsToRemove = assignedIds
                    .Except(normalizedIds)
                    .ToArray();

                if (permissionIdsToRemove.Length > 0)
                {
                    await rolePermissionRepository.RemoveRangeAsync(
                        roleId,
                        permissionIdsToRemove,
                        transactionToken);
                }

                if (permissionIdsToAdd.Length > 0)
                {
                    await rolePermissionRepository.AddRangeAsync(
                        CreateAssignments(roleId, permissionIdsToAdd),
                        transactionToken);
                }

                if (permissionIdsToRemove.Length > 0 ||
                    permissionIdsToAdd.Length > 0)
                {
                    permissionsChanged = true;

                    await rolePermissionRepository.SaveChangesAsync(
                        transactionToken);

                    await sessionInvalidator.InvalidateForRoleAsync(
                        roleId,
                        transactionToken);
                }

                return true;
            },
            cancellationToken);

        if (permissionsChanged)
        {
            await NotifyRoleChangedAsync(
                roleId, "Role permissions were updated.", cancellationToken);
        }

        return await GetPermissionsAsync(roleId, cancellationToken);
    }

    public async Task<IReadOnlyCollection<PermissionResponse>>
        RemovePermissionAsync(
            Guid roleId,
            Guid permissionId,
            CancellationToken cancellationToken = default)
    {
        EnsureRoleId(roleId);

        if (permissionId == Guid.Empty)
        {
            throw new ArgumentException(
                "Permission ID cannot be empty.", nameof(permissionId));
        }

        await EnsureRoleExistsAsync(roleId, cancellationToken);

        if (!await rolePermissionRepository.PermissionExistsAsync(
                permissionId, cancellationToken))
        {
            throw new KeyNotFoundException(
                $"Permission '{permissionId}' was not found.");
        }

        var removed = await rolePermissionRepository.ExecuteInTransactionAsync(
            async transactionToken =>
            {
                if (!await rolePermissionRepository.RemoveAsync(
                        roleId, permissionId, transactionToken))
                {
                    return false;
                }

                await rolePermissionRepository.SaveChangesAsync(
                    transactionToken);

                await sessionInvalidator.InvalidateForRoleAsync(
                    roleId,
                    transactionToken);

                return true;
            },
            cancellationToken);

        if (!removed)
        {
            throw new KeyNotFoundException(
                "This permission is not assigned to the role.");
        }

        await NotifyRoleChangedAsync(
            roleId, "A permission was removed from a role.",
            cancellationToken);

        return await GetPermissionsAsync(roleId, cancellationToken);
    }

    public async Task<IReadOnlyCollection<PermissionResponse>>
        RemoveAllPermissionsAsync(
            Guid roleId,
            CancellationToken cancellationToken = default)
    {
        EnsureRoleId(roleId);

        await EnsureRoleExistsAsync(roleId, cancellationToken);

        var permissionsRemoved = false;

        await rolePermissionRepository.ExecuteInTransactionAsync(
            async transactionToken =>
            {
                var assignedIds =
                    await rolePermissionRepository
                        .GetAssignedPermissionIdsAsync(
                            roleId, transactionToken);

                permissionsRemoved = assignedIds.Count > 0;

                await rolePermissionRepository.RemoveAllForRoleAsync(
                    roleId, transactionToken);

                await rolePermissionRepository.SaveChangesAsync(
                    transactionToken);

                await sessionInvalidator.InvalidateForRoleAsync(
                    roleId,
                    transactionToken);

                return true;
            },
            cancellationToken);

        if (permissionsRemoved)
        {
            await NotifyRoleChangedAsync(
                roleId, "All permissions were removed from a role.",
                cancellationToken);
        }

        return await GetPermissionsAsync(roleId, cancellationToken);
    }

    public async Task<IReadOnlyCollection<PermissionResponse>>
        GetPermissionsAsync(
            Guid roleId,
            CancellationToken cancellationToken = default)
    {
        EnsureRoleId(roleId);

        await EnsureRoleExistsAsync(roleId, cancellationToken);

        var permissions =
            await rolePermissionRepository.GetPermissionsForRoleAsync(
                roleId, cancellationToken);

        return permissions.Select(MapToResponse).ToArray();
    }

    public async Task<IReadOnlyCollection<RoleResponse>>
        GetRolesForPermissionAsync(
            Guid permissionId,
            CancellationToken cancellationToken = default)
    {
        if (permissionId == Guid.Empty)
        {
            throw new ArgumentException(
                "Permission ID cannot be empty.", nameof(permissionId));
        }

        if (!await rolePermissionRepository.PermissionExistsAsync(
                permissionId, cancellationToken))
        {
            throw new KeyNotFoundException(
                $"Permission '{permissionId}' was not found.");
        }

        var roles =
            await rolePermissionRepository.GetRolesForPermissionAsync(
                permissionId, cancellationToken);

        return roles.Select(MapToResponse).ToArray();
    }

    private async Task NotifyRoleChangedAsync(
        Guid roleId,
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
                    "/organization/roles",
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

    private static RolePermission[] CreateAssignments(
        Guid roleId,
        IReadOnlyCollection<Guid> permissionIds)
    {
        var assignedUtc = DateTimeOffset.UtcNow;

        return permissionIds.Select(permissionId => new RolePermission
        {
            RoleId = roleId,
            PermissionId = permissionId,
            AssignedUtc = assignedUtc
        }).ToArray();
    }

    private static void EnsureRoleId(Guid roleId)
    {
        if (roleId == Guid.Empty)
        {
            throw new ArgumentException(
                "Role ID cannot be empty.", nameof(roleId));
        }
    }

    private static Guid[] NormalizePermissionIds(
        IReadOnlyCollection<Guid> permissionIds)
    {
        ArgumentNullException.ThrowIfNull(permissionIds);

        if (permissionIds.Any(permissionId => permissionId == Guid.Empty))
        {
            throw new ArgumentException(
                "Permission IDs cannot contain an empty value.",
                nameof(permissionIds));
        }

        return permissionIds.Distinct().ToArray();
    }

    private async Task EnsureRoleExistsAsync(
        Guid roleId,
        CancellationToken cancellationToken)
    {
        if (!await rolePermissionRepository.RoleExistsAsync(
                roleId, cancellationToken))
        {
            throw new KeyNotFoundException(
                $"Role '{roleId}' was not found.");
        }
    }

    private async Task EnsurePermissionsExistAsync(
        IReadOnlyCollection<Guid> permissionIds,
        CancellationToken cancellationToken)
    {
        var existingIds =
            await rolePermissionRepository.GetExistingPermissionIdsAsync(
                permissionIds, cancellationToken);

        var existingIdSet = existingIds.ToHashSet();

        var missingIds = permissionIds
            .Where(permissionId => !existingIdSet.Contains(permissionId))
            .OrderBy(permissionId => permissionId)
            .ToArray();

        if (missingIds.Length > 0)
        {
            throw new KeyNotFoundException(
                "One or more permissions were not found: " +
                string.Join(", ", missingIds.Select(id => $"'{id}'")) +
                ".");
        }
    }

    private static PermissionResponse MapToResponse(
        Permission permission)
    {
        return new PermissionResponse
        {
            Id = permission.Id,
            Code = permission.Code,
            Name = permission.Name,
            Description = permission.Description,
            CreatedUtc = permission.CreatedUtc
        };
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
}
