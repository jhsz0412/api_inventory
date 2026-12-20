namespace Notifications.Application.Contracts;

/// <summary>
/// Resolves the active Identity user that owns an employee. Implemented by an
/// adapter in the API host so the Notifications module never references the
/// Identity DbContext.
/// </summary>
public interface INotificationRecipientDirectory
{
    Task<Guid?> GetActiveUserIdByEmployeeIdAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default);
}
