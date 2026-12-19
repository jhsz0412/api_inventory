using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;

namespace Requisitions.Presentation.Controllers;

[ApiController]
[Route("api/requisitions/tracking")]
public sealed class RequisitionTrackingController(IRequisitionTrackingQuery query) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = "permission:requisitions.read")]
    [ProducesResponseType(typeof(RequisitionTrackingResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RequisitionTrackingResponse>> Get(
        [FromQuery] RequisitionTrackingRequest request, CancellationToken cancellationToken)
    {
        try { return Ok(await query.GetAsync(request, cancellationToken)); }
        catch (ArgumentException exception) { return BadRequest(new { message = exception.Message }); }
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "permission:requisitions.read")]
    [ProducesResponseType(typeof(RequisitionTrackingDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RequisitionTrackingDetailResponse>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var result = await query.GetByIdAsync(id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }
}
