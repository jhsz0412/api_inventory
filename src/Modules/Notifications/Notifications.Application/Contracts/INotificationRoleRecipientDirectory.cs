namespace Notifications.Application.Contracts;

/// <summary>
/// Resolves active employee ids that hold a named Identity role. Implemented
/// by an adapter in the API host so the Notifications module never references
/// the Identity DbContext.
/// </summary>
public interface INotificationRoleRecipientDirectory
{
    Task<IReadOnlyList<Guid>> GetActiveEmployeeIdsByRoleNameAsync(
        string roleName,
        CancellationToken cancellationToken = default);
}
