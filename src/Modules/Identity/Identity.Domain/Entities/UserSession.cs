namespace Identity.Domain.Entities;

public sealed class UserSession
{
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan MaximumLifetime = TimeSpan.FromHours(8);

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string SecurityStamp { get; private set; } = string.Empty;
    public byte[] RefreshTokenHash { get; private set; } = [];
    public byte[]? PreviousRefreshTokenHash { get; private set; }
    public DateTimeOffset? RotatedAtUtc { get; private set; }
    public DateTimeOffset IdleExpiresAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public Guid Version { get; private set; }

    private UserSession() { }

    public UserSession(User user, byte[] refreshTokenHash, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        UserId = user.Id;
        SecurityStamp = user.SecurityStamp;
        RefreshTokenHash = refreshTokenHash;
        ExpiresAtUtc = now.Add(MaximumLifetime);
        RecordActivity(now);
    }

    public bool IsActiveAt(DateTimeOffset now) =>
        RevokedAtUtc is null && IdleExpiresAtUtc > now && ExpiresAtUtc > now;

    public void RecordActivity(DateTimeOffset now)
    {
        var idleDeadline = now.Add(IdleTimeout);
        IdleExpiresAtUtc = idleDeadline < ExpiresAtUtc ? idleDeadline : ExpiresAtUtc;
        Version = Guid.NewGuid();
    }

    public void RotateRefreshToken(byte[] refreshTokenHash, DateTimeOffset now)
    {
        PreviousRefreshTokenHash = RefreshTokenHash;
        RefreshTokenHash = refreshTokenHash;
        RotatedAtUtc = now;
        Version = Guid.NewGuid();
    }

    public void Revoke(DateTimeOffset now)
    {
        RevokedAtUtc = now;
        Version = Guid.NewGuid();
    }
}
