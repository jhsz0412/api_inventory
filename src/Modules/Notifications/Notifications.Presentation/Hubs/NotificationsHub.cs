using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Notifications.Presentation.Hubs;

/// <summary>
/// Authenticated SignalR endpoint for in-app notifications.
///
/// The hub accepts no client commands and performs no broadcasts. The server
/// pushes only to the specific recipient user id resolved from the token, so a
/// connection can never observe another user's notifications.
/// </summary>
[Authorize]
public sealed class NotificationsHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var userId =
            Context.User?.FindFirst("sub")?.Value
            ?? Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (!Guid.TryParse(userId, out _))
        {
            Context.Abort();
            return;
        }

        await base.OnConnectedAsync();
    }
}
