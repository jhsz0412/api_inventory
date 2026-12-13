namespace Identity.Application.Interfaces;

/// <summary>
/// Invalidates the access tokens of users affected by a role or permission
/// change. Tokens embed role and permission claims, so they must be rejected
/// once those assignments change.
/// </summary>
public interface ISessionInvalidator
{
    Task InvalidateUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task InvalidateForRoleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default);

    Task InvalidateForPermissionAsync(
        Guid permissionId,
        CancellationToken cancellationToken = default);
}
