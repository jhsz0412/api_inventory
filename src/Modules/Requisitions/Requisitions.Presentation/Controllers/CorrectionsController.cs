using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;

namespace Requisitions.Presentation.Controllers;

[ApiController]
[Route("api/corrections")]
public sealed class CorrectionsController : ControllerBase
{
    private readonly IRequisitionIssuanceCorrectionService _service;

    public CorrectionsController(IRequisitionIssuanceCorrectionService service)
    {
        _service = service;
    }

    [HttpGet("{correctionId:guid}")]
    [Authorize(Policy = "permission:requisitions.corrections.read")]
    [ProducesResponseType(
        typeof(RequisitionIssuanceCorrectionResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RequisitionIssuanceCorrectionResponse>>
        GetCorrectionById(
            Guid correctionId,
            CancellationToken cancellationToken)
    {
        var correction = await _service.GetByIdAsync(
            correctionId,
            cancellationToken);

        if (correction is null)
            return NotFound();

        return Ok(correction);
    }
}
