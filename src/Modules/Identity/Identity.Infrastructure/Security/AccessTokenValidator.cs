using Identity.Application.Interfaces;

namespace Identity.Infrastructure.Security;

public sealed class AccessTokenValidator(
    IUserRepository userRepository,
    IEmployeeAccountLookup employeeAccountLookup,
    IRevokedTokenRepository revokedTokenRepository)
    : IAccessTokenValidator
{
    public async Task<string?> ValidateAsync(
        Guid userId,
        string? securityStamp,
        string? tokenId,
        CancellationToken cancellationToken = default)
    {
        var user = await userRepository.FindByIdAsync(
            userId,
            cancellationToken);

        if (user is null || !user.IsActive)
        {
            return "The account is inactive or no longer exists.";
        }

        if (string.IsNullOrWhiteSpace(securityStamp) ||
            !string.Equals(
                securityStamp,
                user.SecurityStamp,
                StringComparison.Ordinal))
        {
            return "The access token is no longer valid. " +
                "Please sign in again.";
        }

        if (!await employeeAccountLookup.IsActiveEmployeeAsync(
                user.EmployeeId,
                cancellationToken))
        {
            return "The employee account is inactive.";
        }

        if (string.IsNullOrWhiteSpace(tokenId))
        {
            return "Token ID is missing.";
        }

        if (await revokedTokenRepository.IsRevokedAsync(
                tokenId,
                cancellationToken))
        {
            return "The access token has been revoked.";
        }

        return null;
    }
}
