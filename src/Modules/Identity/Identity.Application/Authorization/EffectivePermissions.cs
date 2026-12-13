namespace Identity.Application.Authorization;

/// <summary>
/// The roles and permissions currently granted to a user through the
/// dynamic role and role-permission assignments stored in the database.
/// </summary>
public sealed class EffectivePermissions
{
    public EffectivePermissions(
        IReadOnlyCollection<string> roles,
        IReadOnlyCollection<string> permissionCodes)
    {
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(permissionCodes);

        Roles = roles.ToArray();
        PermissionCodes = permissionCodes.ToArray();
    }

    public IReadOnlyCollection<string> Roles { get; }

    public IReadOnlyCollection<string> PermissionCodes { get; }

    public bool HasPermission(string permissionCode)
    {
        if (string.IsNullOrWhiteSpace(permissionCode))
            return false;

        return PermissionCodes.Contains(
            permissionCode,
            StringComparer.OrdinalIgnoreCase);
    }
}
