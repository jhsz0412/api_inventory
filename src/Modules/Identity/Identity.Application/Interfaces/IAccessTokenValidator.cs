namespace Identity.Application.Interfaces;

public interface IAccessTokenValidator
{
    /// <summary>
    /// Validates the live account state behind an authenticated access token.
    /// Returns a failure reason, or <see langword="null"/> when the token may
    /// be used.
    /// </summary>
    Task<string?> ValidateAsync(
        Guid userId,
        string? securityStamp,
        string? tokenId,
        CancellationToken cancellationToken = default);
}
