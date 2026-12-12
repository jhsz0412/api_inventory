using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;

namespace Requisitions.Presentation.Controllers;

[ApiController]
[Route("api/returns")]
public sealed class ReturnsController : ControllerBase
{
    private readonly IRequisitionIssuanceReturnService _service;

    public ReturnsController(IRequisitionIssuanceReturnService service)
    {
        _service = service;
    }

    [HttpGet("{returnId:guid}")]
    [Authorize(Policy = "permission:requisitions.returns.read")]
    [ProducesResponseType(
        typeof(RequisitionIssuanceReturnResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RequisitionIssuanceReturnResponse>>
        GetReturnById(
            Guid returnId,
            CancellationToken cancellationToken)
    {
        var returnDocument = await _service.GetByIdAsync(
            returnId,
            cancellationToken);

        if (returnDocument is null)
            return NotFound();

        return Ok(returnDocument);
    }
}
