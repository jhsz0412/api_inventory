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
    private readonly IRequisitionIssuanceReturnService _returnService;
    private readonly IRequisitionIssuanceCorrectionService _correctionService;

    public IssuancesController(
        IRequisitionIssuanceService service,
        IRequisitionIssuanceReturnService returnService,
        IRequisitionIssuanceCorrectionService correctionService)
    {
        _service = service;
        _returnService = returnService;
        _correctionService = correctionService;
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

    [HttpPost("{issuanceId:guid}/returns")]
    [Authorize(Policy = "permission:requisitions.returns.create")]
    [Authorize(Policy = "warehouse-operations")]
    [ProducesResponseType(
        typeof(RequisitionIssuanceReturnResponse),
        StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RequisitionIssuanceReturnResponse>>
        CreateReturn(
            Guid issuanceId,
            [FromBody] CreateRequisitionIssuanceReturnRequest request,
            CancellationToken cancellationToken)
    {
        try
        {
            var returnDocument = await _returnService.CreateAsync(
                issuanceId,
                request,
                cancellationToken);

            return CreatedAtAction(
                "GetReturnById",
                "Returns",
                new { returnId = returnDocument.Id },
                returnDocument);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("{issuanceId:guid}/returns")]
    [Authorize(Policy = "permission:requisitions.returns.read")]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<RequisitionIssuanceReturnResponse>),
        StatusCodes.Status200OK)]
    public async Task<
        ActionResult<IReadOnlyCollection<RequisitionIssuanceReturnResponse>>>
        GetReturns(
            Guid issuanceId,
            CancellationToken cancellationToken)
    {
        var returns = await _returnService.GetByIssuanceIdAsync(
            issuanceId,
            cancellationToken);

        return Ok(returns);
    }

    [HttpPost("{issuanceId:guid}/corrections")]
    [Authorize(Policy = "permission:requisitions.corrections.create")]
    [Authorize(Policy = "warehouse-operations")]
    [ProducesResponseType(
        typeof(RequisitionIssuanceCorrectionResponse),
        StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RequisitionIssuanceCorrectionResponse>>
        CreateCorrection(
            Guid issuanceId,
            [FromBody] CreateRequisitionIssuanceCorrectionRequest request,
            CancellationToken cancellationToken)
    {
        var correctedByEmployeeId = GetEmployeeId();

        if (correctedByEmployeeId is null)
            return Unauthorized();

        try
        {
            var correction = await _correctionService.CreateAsync(
                issuanceId,
                request,
                correctedByEmployeeId.Value,
                cancellationToken);

            return CreatedAtAction(
                "GetCorrectionById",
                "Corrections",
                new { correctionId = correction.Id },
                correction);
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("{issuanceId:guid}/corrections")]
    [Authorize(Policy = "permission:requisitions.corrections.read")]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<RequisitionIssuanceCorrectionResponse>),
        StatusCodes.Status200OK)]
    public async Task<
        ActionResult<IReadOnlyCollection<RequisitionIssuanceCorrectionResponse>>>
        GetCorrections(
            Guid issuanceId,
            CancellationToken cancellationToken)
    {
        var corrections = await _correctionService.GetByIssuanceIdAsync(
            issuanceId,
            cancellationToken);

        return Ok(corrections);
    }

    private Guid? GetEmployeeId()
    {
        var value = User.FindFirst("employeeId")?.Value;

        return Guid.TryParse(value, out var id) ? id : null;
    }
}
