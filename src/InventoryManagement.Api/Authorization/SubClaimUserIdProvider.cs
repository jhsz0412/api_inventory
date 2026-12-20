using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;

namespace InventoryManagement.Api.Authorization;

/// <summary>
/// Maps a SignalR connection to the authenticated user id using the same claim
/// the REST API uses. The value is normalized to the GUID "D" format so it
/// matches <c>Guid.ToString()</c> used by targeted server pushes.
/// </summary>
public sealed class SubClaimUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection)
    {
        var value =
            connection.User?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? connection.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        return Guid.TryParse(value, out var userId)
            ? userId.ToString()
            : null;
    }
}
