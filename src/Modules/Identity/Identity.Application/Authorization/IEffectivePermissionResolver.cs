namespace Identity.Application.Authorization;

/// <summary>
/// Resolves the effective roles and permissions of a user from the current
/// role and role-permission assignments.
/// </summary>
public interface IEffectivePermissionResolver
{
    Task<EffectivePermissions> ResolveForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);
}
