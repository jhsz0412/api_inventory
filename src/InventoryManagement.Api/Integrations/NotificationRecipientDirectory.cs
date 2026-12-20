using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Notifications.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// Resolves the active Identity user for an employee. The Notifications module
/// never references the Identity DbContext directly; this adapter is the only
/// bridge between the two.
/// </summary>
public sealed class NotificationRecipientDirectory(
    IdentityDbContext identityDbContext) : INotificationRecipientDirectory
{
    public async Task<Guid?> GetActiveUserIdByEmployeeIdAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        if (employeeId == Guid.Empty)
            return null;

        return await identityDbContext.Users
            .AsNoTracking()
            .Where(user =>
                user.EmployeeId == employeeId &&
                user.IsActive)
            .Select(user => (Guid?)user.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
