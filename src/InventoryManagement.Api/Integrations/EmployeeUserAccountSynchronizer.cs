using Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Organization.Application.Contracts;

namespace InventoryManagement.Api.Integrations;

public sealed class EmployeeUserAccountSynchronizer(
    IdentityDbContext identityDbContext)
    : IEmployeeUserAccountSynchronizer
{
    public async Task InvalidateSessionsAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        if (employeeId == Guid.Empty)
        {
            return;
        }

        var user = await identityDbContext.Users
            .FirstOrDefaultAsync(
                item => item.EmployeeId == employeeId,
                cancellationToken);

        if (user is null)
        {
            return;
        }

        // Rotating the security stamp invalidates every access token that was
        // issued before the employee status changed, without changing the
        // user's own IsActive status.
        user.InvalidateSessions();

        await identityDbContext.SaveChangesAsync(cancellationToken);
    }
}
