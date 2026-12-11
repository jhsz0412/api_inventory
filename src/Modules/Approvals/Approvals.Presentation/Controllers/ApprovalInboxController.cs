using Approvals.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Approvals.Presentation.Controllers;

[ApiController]
[Route("api/approvals/inbox")]
[Authorize]
public sealed class ApprovalInboxController(
    IApprovalInboxService inboxService) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = "permission:approvals.inbox.read")]
    public async Task<IActionResult> GetPending(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? departmentId = null,
        CancellationToken cancellationToken = default)
    {
        var employeeId = GetEmployeeId();
        if (employeeId is null) return Unauthorized();

        try
        {
            return Ok(await inboxService.GetPendingForEmployeeAsync(
                employeeId.Value,
                page,
                pageSize,
                departmentId,
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    private Guid? GetEmployeeId()
    {
        var value = User.FindFirst("employeeId")?.Value;
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
