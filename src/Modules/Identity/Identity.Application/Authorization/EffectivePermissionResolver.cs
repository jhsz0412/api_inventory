using Identity.Application.Interfaces;

namespace Identity.Application.Authorization;

public sealed class EffectivePermissionResolver(
    IUserRoleRepository userRoleRepository,
    IRolePermissionRepository rolePermissionRepository)
    : IEffectivePermissionResolver
{
    public async Task<EffectivePermissions> ResolveForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException(
                "User ID is required.", nameof(userId));
        }

        var roles = await userRoleRepository.GetRolesForUserAsync(
            userId,
            cancellationToken);

        var roleNames = roles
            .Select(role => role.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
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
                if (!string.IsNullOrWhiteSpace(permission.Code))
                {
                    permissionCodes.Add(permission.Code);
                }
            }
        }

        var orderedPermissionCodes = permissionCodes
            .OrderBy(code => code, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new EffectivePermissions(
            roleNames,
            orderedPermissionCodes);
    }
}
