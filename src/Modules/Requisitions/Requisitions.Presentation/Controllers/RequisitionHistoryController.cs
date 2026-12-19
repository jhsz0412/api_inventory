using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;

namespace Requisitions.Presentation.Controllers;

[ApiController]
[Route("api/requisitions/history")]
public sealed class RequisitionHistoryController(IRequisitionHistoryQuery query) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = "permission:requisitions.read")]
    [ProducesResponseType(typeof(RequisitionHistoryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RequisitionHistoryResponse>> Get([FromQuery] RequisitionHistoryRequest request, CancellationToken cancellationToken)
    {
        try { return Ok(await query.GetAsync(request, cancellationToken)); }
        catch (ArgumentException exception) { return BadRequest(new { message = exception.Message }); }
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "permission:requisitions.read")]
    [ProducesResponseType(typeof(RequisitionHistoryDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RequisitionHistoryDetailResponse>> GetById(Guid id, [FromQuery] RequisitionHistoryRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await query.GetByIdAsync(id, request, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (ArgumentException exception) { return BadRequest(new { message = exception.Message }); }
    }
}
