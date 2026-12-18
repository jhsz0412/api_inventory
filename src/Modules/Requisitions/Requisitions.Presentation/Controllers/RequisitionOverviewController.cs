using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;

namespace Requisitions.Presentation.Controllers;

[ApiController]
[Route("api/requisitions/overview")]
public sealed class RequisitionOverviewController(IRequisitionOverviewQuery query) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = "permission:requisitions.read")]
    [ProducesResponseType(typeof(RequisitionOverviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<RequisitionOverviewResponse>> Get(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await query.GetAsync(cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = exception.Message });
        }
    }
}
