using BuildingBlocks.Application.Caching;
using BuildingBlocks.Application.Notifications;
using Identity.Application.DTOs.Permissions;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class PermissionService(
    IPermissionRepository permissionRepository,
    ISessionInvalidator sessionInvalidator,
    ISystemNotificationSink? notificationSink = null,
    ICacheService? cache = null) : IPermissionService
{
    private const string PermissionsCacheKey = "identity:permissions";
    private static readonly TimeSpan PermissionsCacheDuration = TimeSpan.FromSeconds(60);

    public async Task<PermissionResponse> CreateAsync(
        CreatePermissionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var code = ValidateCode(request.Code);
        var name = ValidateName(request.Name);
        var description = ValidateDescription(request.Description);

        if (await permissionRepository.ExistsByCodeAsync(
                code, cancellationToken))
        {
            throw new InvalidOperationException(
                $"A permission with code '{code}' already exists.");
        }

        var permission = new Permission
        {
            Code = code,
            Name = name,
            Description = description,
            CreatedUtc = DateTimeOffset.UtcNow
        };

        await permissionRepository.AddAsync(
            permission, cancellationToken);

        await permissionRepository.SaveChangesAsync(cancellationToken);
        await InvalidatePermissionsCacheAsync(cancellationToken);

        return MapToResponse(permission);
    }

    public async Task<IReadOnlyCollection<PermissionResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        if (cache is null)
        {
            var permissions = await permissionRepository.GetAllAsync(
                cancellationToken);

            return permissions.Select(MapToResponse).ToArray();
        }

        return await cache.GetOrCreateAsync(
            PermissionsCacheKey,
            async token =>
            {
                var permissions = await permissionRepository.GetAllAsync(token);

                return permissions.Select(MapToResponse).ToArray();
            },
            PermissionsCacheDuration,
            cancellationToken);
    }

    public async Task<PermissionResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Permission ID cannot be empty.", nameof(id));
        }

        var permission = await permissionRepository.GetByIdAsync(
            id, cancellationToken);

        return permission is null ? null : MapToResponse(permission);
    }

    public async Task<PermissionResponse?> UpdateAsync(
        Guid id,
        UpdatePermissionRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (id == Guid.Empty)
            return null;

        var code = ValidateCode(request.Code);
        var name = ValidateName(request.Name);
        var description = ValidateDescription(request.Description);

        var permission = await permissionRepository.FindByIdAsync(
            id, cancellationToken);

        if (permission is null)
            return null;

        if (await permissionRepository.ExistsByCodeForOtherPermissionAsync(
                code, id, cancellationToken))
        {
            throw new InvalidOperationException(
                $"A permission with code '{code}' already exists.");
        }

        var codeChanged = !string.Equals(
            permission.Code,
            code,
            StringComparison.Ordinal);

        await permissionRepository.ExecuteInTransactionAsync(
            async transactionToken =>
            {
                permission.Code = code;
                permission.Name = name;
                permission.Description = description;

                await permissionRepository.SaveChangesAsync(
                    transactionToken);

                if (codeChanged)
                {
                    await sessionInvalidator.InvalidateForPermissionAsync(
                        permission.Id,
                        transactionToken);
                }

                return true;
            },
            cancellationToken);

        await InvalidatePermissionsCacheAsync(cancellationToken);

        await NotifyPermissionChangedAsync(
            $"Permission '{permission.Code}' was updated.", cancellationToken);

        return MapToResponse(permission);
    }

    public async Task<bool> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
            return false;

        var permission = await permissionRepository.FindByIdAsync(
            id, cancellationToken);

        if (permission is null)
            return false;

        if (await permissionRepository.IsAssignedToRolesAsync(
                id, cancellationToken))
        {
            throw new InvalidOperationException(
                "The permission cannot be deleted because it is assigned " +
                "to one or more roles.");
        }

        await permissionRepository.RemoveAsync(
            permission, cancellationToken);

        await permissionRepository.SaveChangesAsync(cancellationToken);
        await InvalidatePermissionsCacheAsync(cancellationToken);

        await NotifyPermissionChangedAsync(
            $"Permission '{permission.Code}' was deleted.", cancellationToken);

        return true;
    }

    private Task InvalidatePermissionsCacheAsync(CancellationToken cancellationToken) =>
        cache?.RemoveAsync(PermissionsCacheKey, cancellationToken)
        ?? Task.CompletedTask;

    private async Task NotifyPermissionChangedAsync(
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
                    "/organization/permissions"),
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

    private static string ValidateCode(string code)
    {
        var normalized = code.Trim().ToLowerInvariant();

        if (normalized.Length < 3 || normalized.Length > 150)
        {
            throw new ArgumentException(
                "Permission code must contain between 3 and 150 characters.",
                nameof(code));
        }

        if (normalized.Any(char.IsWhiteSpace))
        {
            throw new ArgumentException(
                "Permission code cannot contain whitespace.",
                nameof(code));
        }

        return normalized;
    }

    private static string ValidateName(string name)
    {
        var trimmed = name.Trim();

        if (trimmed.Length < 2 || trimmed.Length > 150)
        {
            throw new ArgumentException(
                "Permission name must contain between 2 and 150 characters.",
                nameof(name));
        }

        return trimmed;
    }

    private static string? ValidateDescription(string? description)
    {
        var trimmed = string.IsNullOrWhiteSpace(description)
            ? null
            : description.Trim();

        if (trimmed?.Length > 500)
        {
            throw new ArgumentException(
                "Permission description cannot exceed 500 characters.",
                nameof(description));
        }

        return trimmed;
    }

    private static PermissionResponse MapToResponse(Permission permission)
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
}
