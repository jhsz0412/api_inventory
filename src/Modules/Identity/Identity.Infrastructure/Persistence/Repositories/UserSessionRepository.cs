using Identity.Application.Interfaces;
using Identity.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Identity.Infrastructure.Persistence.Repositories;

public sealed class UserSessionRepository(IdentityDbContext context) : IUserSessionRepository
{
    public Task<UserSession?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        context.UserSessions.AsNoTracking().SingleOrDefaultAsync(session => session.Id == id, cancellationToken);

    public Task<bool> IsActiveAsync(
        Guid id, Guid userId, string? securityStamp, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.UserSessions.AnyAsync(session => session.Id == id && session.UserId == userId &&
            session.SecurityStamp == securityStamp && session.RevokedAtUtc == null &&
            session.ExpiresAtUtc > now && session.IdleExpiresAtUtc > now, cancellationToken);

    public async Task AddAsync(UserSession session, CancellationToken cancellationToken)
    {
        var entry = context.UserSessions.Add(session);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            entry.State = EntityState.Detached;
        }
    }

    public async Task<bool> TryUpdateAsync(
        UserSession session, Guid originalVersion, CancellationToken cancellationToken)
    {
        var entry = context.UserSessions.Update(session);
        entry.Property(value => value.Version).OriginalValue = originalVersion;

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
        finally
        {
            entry.State = EntityState.Detached;
        }
    }
}
