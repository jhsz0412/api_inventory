using Identity.Domain.Entities;

namespace Identity.Application.Interfaces;

public interface IUserSessionRepository
{
    Task<UserSession?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> IsActiveAsync(Guid id, Guid userId, string? securityStamp, DateTimeOffset now, CancellationToken cancellationToken);
    Task AddAsync(UserSession session, CancellationToken cancellationToken);
    Task<bool> TryUpdateAsync(UserSession session, Guid originalVersion, CancellationToken cancellationToken);
}
