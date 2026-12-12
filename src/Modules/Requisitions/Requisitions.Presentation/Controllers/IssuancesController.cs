using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Requisitions.Application.DTOs;
using Requisitions.Application.Interfaces;

namespace Requisitions.Presentation.Controllers;

[ApiController]
[Route("api/issuances")]
public sealed class IssuancesController : ControllerBase
{
    private readonly IRequisitionIssuanceService _service;

    public IssuancesController(IRequisitionIssuanceService service)
    {
        _service = service;
    }

    [HttpGet("{issuanceId:guid}")]
    [Authorize(Policy = "permission:requisitions.issuances.read")]
    [ProducesResponseType(
        typeof(RequisitionIssuanceDetailResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RequisitionIssuanceDetailResponse>> GetById(
        Guid issuanceId,
        CancellationToken cancellationToken)
    {
        var issuance = await _service.GetByIdAsync(
            issuanceId,
            cancellationToken);

        if (issuance is null)
            return NotFound();

        return Ok(issuance);
    }
}
