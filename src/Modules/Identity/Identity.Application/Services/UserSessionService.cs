using System.Security.Cryptography;
using Identity.Application.Authorization;
using Identity.Application.DTOs.Users;
using Identity.Application.Interfaces;
using Identity.Domain.Entities;

namespace Identity.Application.Services;

public sealed class UserSessionService(
    IUserSessionRepository sessions,
    IUserRepository users,
    IEmployeeAccountLookup employeeAccounts,
    IEffectivePermissionResolver permissions,
    IJwtTokenService jwtTokens,
    TimeProvider clock)
{
    public const string SessionClaim = "inventory_session";
    private static readonly TimeSpan RotationOverlap = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan MinimumActivityInterval = TimeSpan.FromSeconds(30);

    public Task<bool> IsActiveAsync(
        Guid sessionId, Guid userId, string? securityStamp, CancellationToken cancellationToken) =>
        sessions.IsActiveAsync(sessionId, userId, securityStamp, clock.GetUtcNow(), cancellationToken);

    public async Task<SessionTokens> CreateAsync(User user, CancellationToken cancellationToken)
    {
        var secret = GenerateSecret();
        var session = new UserSession(user, HashSecret(secret), clock.GetUtcNow());
        var tokens = await IssueTokensAsync(user, session, secret, cancellationToken)
            ?? throw new UnauthorizedAccessException("The session has expired.");
        await sessions.AddAsync(session, cancellationToken);
        return tokens;
    }

    public async Task<(SessionTokens? Tokens, bool Retry)> RefreshAsync(
        string? refreshToken, Guid? expectedSessionId, CancellationToken cancellationToken)
    {
        if (!TryReadToken(refreshToken, out var sessionId, out var tokenHash) ||
            (expectedSessionId.HasValue && expectedSessionId != sessionId))
            return (null, false);

        var session = await sessions.FindAsync(sessionId, cancellationToken);
        var now = clock.GetUtcNow();
        if (session is null || !session.IsActiveAt(now))
            return (null, false);

        if (!CryptographicOperations.FixedTimeEquals(session.RefreshTokenHash, tokenHash))
        {
            // Another tab may still be receiving its refreshed cookie. The old
            // token is never exchanged for credentials.
            var concurrentRotation = session.RotatedAtUtc > now.Subtract(RotationOverlap) &&
                session.PreviousRefreshTokenHash is { } previous &&
                CryptographicOperations.FixedTimeEquals(previous, tokenHash);
            return (null, concurrentRotation);
        }

        var user = await users.FindByIdAsync(session.UserId, cancellationToken);
        if (user is null || !user.IsActive ||
            !string.Equals(user.SecurityStamp, session.SecurityStamp, StringComparison.Ordinal) ||
            !await employeeAccounts.IsActiveEmployeeAsync(user.EmployeeId, cancellationToken))
            return (null, false);

        var secret = GenerateSecret();
        var tokens = await IssueTokensAsync(user, session, secret, cancellationToken);
        now = clock.GetUtcNow();
        if (tokens is null || !session.IsActiveAt(now)) return (null, false);

        var version = session.Version;
        session.RotateRefreshToken(HashSecret(secret), now);
        if (await sessions.TryUpdateAsync(session, version, cancellationToken))
            return (tokens, false);

        return (null, true);
    }

    public async Task<DateTimeOffset?> RecordActivityAsync(
        Guid sessionId, Guid userId, string? securityStamp, CancellationToken cancellationToken)
    {
        // The row can be modified by a concurrent refresh or activity request.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var session = await sessions.FindAsync(sessionId, cancellationToken);
            var now = clock.GetUtcNow();
            if (session is null || session.UserId != userId ||
                !string.Equals(session.SecurityStamp, securityStamp, StringComparison.Ordinal) ||
                !session.IsActiveAt(now))
                return null;

            var version = session.Version;
            var previousDeadline = session.IdleExpiresAtUtc;
            session.RecordActivity(now);
            if (session.IdleExpiresAtUtc - previousDeadline < MinimumActivityInterval)
                return previousDeadline;

            if (await sessions.TryUpdateAsync(session, version, cancellationToken))
                return session.IdleExpiresAtUtc;
        }

        // If each attempt raced with a different write, return the current state.
        var latest = await sessions.FindAsync(sessionId, cancellationToken);
        return latest is not null && latest.UserId == userId &&
            latest.SecurityStamp == securityStamp && latest.IsActiveAt(clock.GetUtcNow())
            ? latest.IdleExpiresAtUtc
            : null;
    }

    public Task<bool> RevokeByAccessTokenAsync(
        Guid sessionId, Guid userId, CancellationToken cancellationToken) =>
        RevokeAsync(sessionId, session => session.UserId == userId, cancellationToken);

    public Task<bool> RevokeByRefreshTokenAsync(
        string? refreshToken, Guid? expectedSessionId, CancellationToken cancellationToken)
    {
        if (!TryReadToken(refreshToken, out var sessionId, out var tokenHash) ||
            (expectedSessionId.HasValue && expectedSessionId != sessionId))
            return Task.FromResult(false);

        return RevokeAsync(sessionId, session =>
            CryptographicOperations.FixedTimeEquals(session.RefreshTokenHash, tokenHash), cancellationToken);
    }

    private async Task<bool> RevokeAsync(
        Guid sessionId, Func<UserSession, bool> ownsSession, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var session = await sessions.FindAsync(sessionId, cancellationToken);
            if (session is null || !ownsSession(session)) return false;
            if (session.RevokedAtUtc.HasValue) return true;

            var version = session.Version;
            session.Revoke(clock.GetUtcNow());
            if (await sessions.TryUpdateAsync(session, version, cancellationToken))
                return true;
        }

        throw new InvalidOperationException("The session changed while signing out.");
    }

    private async Task<SessionTokens?> IssueTokensAsync(
        User user, UserSession session, string secret, CancellationToken cancellationToken)
    {
        var effective = await permissions.ResolveForUserAsync(user.Id, cancellationToken);
        if (!session.IsActiveAt(clock.GetUtcNow().AddSeconds(1))) return null;

        var token = jwtTokens.GenerateAccessToken(
            user, effective.Roles, effective.PermissionCodes, session.Id, session.IdleExpiresAtUtc);

        return new SessionTokens(new LoginResponse
        {
            Id = user.Id,
            EmployeeId = user.EmployeeId,
            UserName = user.UserName,
            Email = user.Email,
            AccessToken = token.AccessToken,
            ExpiresAtUtc = token.ExpiresAtUtc,
            SessionId = session.Id,
            IdleExpiresAtUtc = session.IdleExpiresAtUtc,
            SessionExpiresAtUtc = session.ExpiresAtUtc
        }, $"{session.Id:N}.{secret}");
    }

    private static string GenerateSecret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private static byte[] HashSecret(string secret) =>
        SHA256.HashData(Convert.FromHexString(secret));

    private static bool TryReadToken(string? token, out Guid sessionId, out byte[] tokenHash)
    {
        sessionId = default;
        tokenHash = [];
        if (token is not { Length: 97 } || token[32] != '.' ||
            !Guid.TryParseExact(token.AsSpan(0, 32), "N", out sessionId))
            return false;

        var secret = token.AsSpan(33);
        Span<byte> bytes = stackalloc byte[32];
        if (Convert.FromHexString(secret, bytes, out _, out _) != System.Buffers.OperationStatus.Done)
            return false;

        tokenHash = SHA256.HashData(bytes);
        return true;
    }
}
