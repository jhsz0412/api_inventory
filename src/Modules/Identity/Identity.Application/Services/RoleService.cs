using BuildingBlocks.Application.Notifications;
using Identity.Application.DTOs.Roles;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class RoleService(
    IRoleRepository roleRepository,
    ISessionInvalidator sessionInvalidator,
    ISystemNotificationSink? notificationSink = null) : IRoleService
{
    public async Task<RoleResponse> CreateAsync(
        CreateRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var name = ValidateName(request.Name);
        var description = ValidateDescription(request.Description);

        if (await roleRepository.ExistsByNameAsync(
                name, cancellationToken))
        {
            throw new InvalidOperationException(
                $"A role named '{name}' already exists.");
        }

        var role = new Role
        {
            Name = name,
            Description = description,
            CreatedUtc = DateTimeOffset.UtcNow
        };

        await roleRepository.AddAsync(role, cancellationToken);
        await roleRepository.SaveChangesAsync(cancellationToken);

        return MapToResponse(role);
    }

    public async Task<IReadOnlyCollection<RoleResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var roles = await roleRepository.GetAllAsync(cancellationToken);

        return roles.Select(MapToResponse).ToArray();
    }

    public async Task<RoleResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException(
                "Role ID cannot be empty.", nameof(id));
        }

        var role = await roleRepository.GetByIdAsync(
            id, cancellationToken);

        return role is null ? null : MapToResponse(role);
    }

    public async Task<RoleResponse?> UpdateAsync(
        Guid id,
        UpdateRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (id == Guid.Empty)
            return null;

        var name = ValidateName(request.Name);
        var description = ValidateDescription(request.Description);

        var role = await roleRepository.FindByIdAsync(
            id, cancellationToken);

        if (role is null)
            return null;

        if (await roleRepository.ExistsByNameForOtherRoleAsync(
                name, id, cancellationToken))
        {
            throw new InvalidOperationException(
                $"A role named '{name}' already exists.");
        }

        var nameChanged = !string.Equals(
            role.Name,
            name,
            StringComparison.Ordinal);
        var previousName = role.Name;

        await roleRepository.ExecuteInTransactionAsync(
            async transactionToken =>
            {
                role.Name = name;
                role.Description = description;

                await roleRepository.SaveChangesAsync(transactionToken);

                if (nameChanged)
                {
                    await sessionInvalidator.InvalidateForRoleAsync(
                        role.Id,
                        transactionToken);
                }

                return true;
            },
            cancellationToken);

        if (nameChanged)
        {
            await NotifyRoleChangedAsync(
                $"Role '{previousName}' was renamed to '{role.Name}'.",
                role.Id,
                cancellationToken);
        }

        return MapToResponse(role);
    }

    public async Task<bool> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty)
            return false;

        var role = await roleRepository.FindByIdAsync(
            id, cancellationToken);

        if (role is null)
            return false;

        if (await roleRepository.IsAssignedToUsersAsync(
                id, cancellationToken))
        {
            throw new InvalidOperationException(
                "The role cannot be deleted because it is assigned to " +
                "one or more users.");
        }

        await roleRepository.RemoveAsync(role, cancellationToken);
        await roleRepository.SaveChangesAsync(cancellationToken);

        return true;
    }

    private async Task NotifyRoleChangedAsync(
        string summary,
        Guid roleId,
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

    private static string ValidateName(string name)
    {
        var trimmed = name.Trim();

        if (trimmed.Length < 2 || trimmed.Length > 100)
        {
            throw new ArgumentException(
                "Role name must contain between 2 and 100 characters.",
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
                "Role description cannot exceed 500 characters.",
                nameof(description));
        }

        return trimmed;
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
