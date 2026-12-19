using BuildingBlocks.Application.Security;
using Identity.Application.Authorization;
using Identity.Application.Interfaces;

namespace Identity.Application.Access;

/// <summary>
/// Builds the current request's access context from live user, role,
/// permission and Organization data.
/// </summary>
public sealed class AccessContextProvider(
    ICurrentUserAccessor currentUserAccessor,
    IUserRepository userRepository,
    IEffectivePermissionResolver effectivePermissionResolver,
    IEmployeeAccountLookup employeeAccountLookup)
    : IAccessContextProvider
{
    private Task<AccessContext?>? _resolution;

    public Task<AccessContext?> GetAsync(
        CancellationToken cancellationToken = default)
    {
        _resolution ??= ResolveAsync(cancellationToken);

        return _resolution;
    }

    private async Task<AccessContext?> ResolveAsync(
        CancellationToken cancellationToken)
    {
        var userId = currentUserAccessor.UserId;

        if (userId is null)
        {
            return null;
        }

        var user = await userRepository.FindByIdAsync(
            userId.Value,
            cancellationToken);

        if (user is null || !user.IsActive)
        {
            return null;
        }

        var effectivePermissions =
            await effectivePermissionResolver.ResolveForUserAsync(
                user.Id,
                cancellationToken);

        var departmentId =
            await employeeAccountLookup.GetActiveDepartmentIdAsync(
                user.EmployeeId,
                cancellationToken);

        return new AccessContext(
            user.Id,
            user.EmployeeId,
            departmentId,
            effectivePermissions.PermissionCodes,
            isSystemAdministrator: effectivePermissions.Roles.Contains(
                "System Administrator", StringComparer.OrdinalIgnoreCase));
    }
}
