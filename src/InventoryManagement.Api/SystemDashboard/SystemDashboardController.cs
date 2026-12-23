using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InventoryManagement.Api.SystemDashboard;

[ApiController]
[Route("api/system/dashboard")]
[Authorize(Policy = "permission:system.dashboard.read")]
public sealed class SystemDashboardController(
    SystemDashboardService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(SystemDashboardResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<SystemDashboardResponse>> Get(
        CancellationToken cancellationToken)
    {
        var dashboard = await service.GetAsync(cancellationToken);
        return Ok(dashboard);
    }
}
