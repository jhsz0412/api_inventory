using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Notifications.Application.Contracts;
using Notifications.Application.DTOs;

namespace Notifications.Presentation.Controllers;

[ApiController]
[Route("api/notifications")]
[Authorize]
public sealed class NotificationsController(
    INotificationService notificationService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(
        typeof(NotificationPageResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<NotificationPageResponse>> GetHistory(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool unreadOnly = false,
        CancellationToken cancellationToken = default)
    {
        var userId = GetUserId();
        if (userId is null)
            return Unauthorized();

        var history = await notificationService.GetHistoryAsync(
            userId.Value, page, pageSize, unreadOnly, cancellationToken);

        return Ok(history);
    }

    [HttpGet("unread-count")]
    [ProducesResponseType(
        typeof(NotificationUnreadCountResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<NotificationUnreadCountResponse>>
        GetUnreadCount(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (userId is null)
            return Unauthorized();

        var count = await notificationService.GetUnreadCountAsync(
            userId.Value, cancellationToken);

        return Ok(new NotificationUnreadCountResponse { Count = count });
    }

    [HttpPost("{id:guid}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkAsRead(
        Guid id,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (userId is null)
            return Unauthorized();

        var updated = await notificationService.MarkAsReadAsync(
            id, userId.Value, cancellationToken);

        // Another user's notification is reported as not found so the endpoint
        // never confirms that the row exists.
        return updated ? NoContent() : NotFound();
    }

    [HttpPost("read-all")]
    [ProducesResponseType(
        typeof(NotificationMarkAllReadResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<NotificationMarkAllReadResponse>>
        MarkAllAsRead(CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (userId is null)
            return Unauthorized();

        var updated = await notificationService.MarkAllAsReadAsync(
            userId.Value, cancellationToken);

        return Ok(new NotificationMarkAllReadResponse
        {
            UpdatedCount = updated
        });
    }

    [HttpPost("read-by-route")]
    [ProducesResponseType(
        typeof(NotificationMarkAllReadResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<NotificationMarkAllReadResponse>>
        MarkAsReadByRoute(
            [FromBody] MarkNotificationsReadByRouteRequest request,
            CancellationToken cancellationToken)
    {
        var userId = GetUserId();
        if (userId is null)
            return Unauthorized();

        if (string.IsNullOrWhiteSpace(request.Route))
            return BadRequest(new { message = "Route is required." });

        var updated = await notificationService.MarkAsReadByRouteAsync(
            userId.Value, request.Route, cancellationToken);

        return Ok(new NotificationMarkAllReadResponse
        {
            UpdatedCount = updated
        });
    }

    private Guid? GetUserId()
    {
        var value =
            User.FindFirst("sub")?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        return Guid.TryParse(value, out var userId) ? userId : null;
    }
}
