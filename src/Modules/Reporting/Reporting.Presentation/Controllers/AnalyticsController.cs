using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Reporting.Application.DTOs.Analytics;
using Reporting.Application.Interfaces;

namespace Reporting.Presentation.Controllers;

/// <summary>
/// Read-only descriptive analytics endpoints. Each section is protected by
/// the functional permission of the module that owns the source data, and
/// data visibility is resolved on the server from the access context.
/// </summary>
[ApiController]
[Route("api/analytics")]
public sealed class AnalyticsController(IAnalyticsService analyticsService)
    : ControllerBase
{
    [HttpGet("summary")]
    [Authorize]
    [ProducesResponseType(typeof(AnalyticsSummaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AnalyticsSummaryResponse>> GetSummary(
        [FromQuery] AnalyticsFilterRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await analyticsService.GetSummaryAsync(
                request,
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [HttpGet("inventory")]
    [Authorize(Policy = "permission:inventory.stock.read")]
    [ProducesResponseType(typeof(InventoryAnalyticsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<InventoryAnalyticsResponse>> GetInventory(
        [FromQuery] AnalyticsFilterRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await analyticsService.GetInventoryAsync(
                request,
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [HttpGet("requisitions")]
    [Authorize(Policy = "permission:requisitions.read")]
    [ProducesResponseType(typeof(RequisitionAnalyticsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<RequisitionAnalyticsResponse>> GetRequisitions(
        [FromQuery] AnalyticsFilterRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await analyticsService.GetRequisitionsAsync(
                request,
                cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }
}
