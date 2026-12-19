using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Requisitions.Application.DTOs;
using Requisitions.Application.Contracts;
using Requisitions.Application.Interfaces;

namespace Requisitions.Presentation.Controllers;

[ApiController]
[Route("api/requisitions")]
public sealed class RequisitionsController : ControllerBase
{
    private readonly IRequisitionService _service;
    private readonly IRequisitionIssuanceService _issuanceService;

    public RequisitionsController(
        IRequisitionService service,
        IRequisitionIssuanceService issuanceService)
    {
        _service = service;
        _issuanceService = issuanceService;
    }

    [HttpPost]
    [Authorize(Policy = "permission:requisitions.create")]
    [ProducesResponseType(typeof(RequisitionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<RequisitionResponse>> Create(
        [FromBody] CreateRequisitionRequest request,
        CancellationToken cancellationToken)
    {
        var requesterId = GetEmployeeId();

        if (requesterId is null)
            return Unauthorized();

        try
        {
            var requisition = await _service.CreateAsync(
                request,
                requesterId.Value,
                cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = requisition.Id },
                requisition);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet]
    [Authorize(Policy = "permission:requisitions.read")]
    // No query retains the legacy array. paged=true enables the list envelope.
    [ProducesResponseType(typeof(RequisitionListResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<object>> GetAll(
        [FromQuery] RequisitionListRequest request,
        [FromServices] IRequisitionListQuery listQuery,
        CancellationToken cancellationToken)
    {
        if (Request.Query.Count == 0)
            return Ok(await _service.GetAllAsync(cancellationToken));
        try
        {
            return Ok(await listQuery.GetAsync(request, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "permission:requisitions.read")]
    [ProducesResponseType(typeof(RequisitionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RequisitionResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var requisition = await _service.GetByIdAsync(
            id,
            cancellationToken);

        if (requisition is null)
            return NotFound();

        return Ok(requisition);
    }

    [HttpGet("{id:guid}/slip")]
    [Authorize(Policy = "permission:requisitions.read")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(RequisitionSlip), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RequisitionSlip>> GetSlip(Guid id,
        [FromServices] IRequisitionSlipQuery query, CancellationToken cancellationToken)
    {
        var slip = await query.GetAsync(id, cancellationToken);
        return slip is null ? NotFound() : Ok(slip);
    }

    [HttpPut("{id:guid}/received-by")]
    [Authorize(Policy = "permission:requisitions.update")]
    [ProducesResponseType(typeof(RequisitionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RequisitionResponse>> UpdateReceivedBy(
        Guid id,
        [FromBody] UpdateRequisitionReceivedByRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var requisition = await _service.ChangeReceivedByAsync(
                id,
                request,
                cancellationToken);

            if (requisition is null)
                return NotFound(new
                {
                    message = "Requisition was not found."
                });

            return Ok(requisition);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new
            {
                message = exception.Message
            });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new
            {
                message = exception.Message
            });
        }
        catch (KeyNotFoundException exception)
        {
            return BadRequest(new
            {
                message = exception.Message
            });
        }
    }

    [HttpPost("{id:guid}/items")]
    [Authorize(Policy = "permission:requisitions.update")]
    [ProducesResponseType(typeof(RequisitionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RequisitionResponse>> AddItem(
        Guid id,
        [FromBody] AddRequisitionItemRequest request,
        CancellationToken cancellationToken)
        {
            try
            {
                var requisition = await _service.AddItemAsync(
                    id,
                    request,
                    cancellationToken);

                if (requisition is null)
                    return NotFound(new
                    {
                        message = "Requisition was not found."
                    });

                return Ok(requisition);
            }
            catch (ArgumentException exception)
            {
                return BadRequest(new
                {
                    message = exception.Message
                });
            }
            catch (InvalidOperationException exception)
            {
                return BadRequest(new
                {
                    message = exception.Message
                });
            }
    }

    [HttpPost("{id:guid}/items/bulk")]
    [Authorize(Policy = "permission:requisitions.update")]
    [ProducesResponseType(typeof(RequisitionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RequisitionResponse>> AddItems(
        Guid id,
        [FromBody] AddRequisitionItemsRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var requisition = await _service.AddItemsAsync(
                id,
                request,
                cancellationToken);

            if (requisition is null)
                return NotFound(new
                {
                    message = "Requisition was not found."
                });

            return Ok(requisition);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new
            {
                message = exception.Message
            });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new
            {
                message = exception.Message
            });
        }
        catch (KeyNotFoundException exception)
        {
            return BadRequest(new
            {
                message = exception.Message
            });
        }
    }

    [HttpPut("{id:guid}/items/{itemId:guid}")]
    [Authorize(Policy = "permission:requisitions.update")]
    [ProducesResponseType(typeof(RequisitionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RequisitionResponse>> UpdateItem(
        Guid id,
        Guid itemId,
        [FromBody] UpdateRequisitionItemRequest request,
        CancellationToken cancellationToken)
        {
            try
            {
                var requisition = await _service.UpdateItemAsync(
                    id,
                    itemId,
                    request,
                    cancellationToken);

                if (requisition is null)
                    return NotFound(new
                    {
                        message = "Requisition was not found."
                    });

                return Ok(requisition);
            }
            catch (ArgumentException exception)
            {
                return BadRequest(new
                {
                    message = exception.Message
                });
            }
            catch (InvalidOperationException exception)
            {
                return BadRequest(new
                {
                    message = exception.Message
                });
            }
            catch (KeyNotFoundException exception)
            {
                return NotFound(new
                {
                    message = exception.Message
                });
            }
    }

    [HttpDelete("{id:guid}/items/{itemId:guid}")]
    [Authorize(Policy = "permission:requisitions.update")]
    [ProducesResponseType(typeof(RequisitionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RequisitionResponse>> RemoveItem(
        Guid id,
        Guid itemId,
        CancellationToken cancellationToken)
        {
            try
            {
                var requisition = await _service.RemoveItemAsync(
                    id,
                    itemId,
                    cancellationToken);

                if (requisition is null)
                    return NotFound(new
                    {
                        message = "Requisition was not found."
                    });

                return Ok(requisition);
            }
            catch (InvalidOperationException exception)
            {
                return BadRequest(new
                {
                    message = exception.Message
                });
            }
    }


    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = "permission:requisitions.cancel")]
    [ProducesResponseType(typeof(RequisitionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RequisitionResponse>> Cancel(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var requisition = await _service.CancelAsync(
                id,
                cancellationToken);

            if (requisition is null)
                return NotFound(new
                {
                    message = "Requisition was not found."
                });

            return Ok(requisition);
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new
            {
                message = exception.Message
            });
        }
    }


    [HttpPost("{id:guid}/fulfill")]
    [Authorize(Policy = "permission:requisitions.fulfill")]
    [Authorize(Policy = "warehouse-operations")]
    [ProducesResponseType(typeof(RequisitionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RequisitionResponse>> Fulfill(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            // Once a warehouse issuance document exists, the legacy aggregate
            // fulfillment path must not deduct the same requisition again.
            if (await _issuanceService.HasIssuedDocumentAsync(
                    id,
                    cancellationToken))
            {
                return BadRequest(new
                {
                    message = "This requisition has already been issued through " +
                              "a warehouse issuance document. Direct fulfillment " +
                              "is no longer allowed."
                });
            }

            var requisition = await _service.FulfillAsync(
                id,
                cancellationToken);

            if (requisition is null)
                return NotFound(new
                {
                    message = "Requisition was not found."
                });

            return Ok(requisition);
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new
            {
                message = exception.Message
            });
        }
    }

    [HttpPost("{id:guid}/issuances")]
    [Authorize(Policy = "permission:requisitions.issue")]
    [Authorize(Policy = "warehouse-operations")]
    [ProducesResponseType(
        typeof(RequisitionIssuanceDetailResponse),
        StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RequisitionIssuanceDetailResponse>>
        CreateIssuance(
            Guid id,
            [FromBody] CreateRequisitionIssuanceRequest request,
            CancellationToken cancellationToken)
    {
        var issuedByEmployeeId = GetEmployeeId();

        if (issuedByEmployeeId is null)
            return Unauthorized();

        try
        {
            var issuance = await _issuanceService.CreateAsync(
                id,
                request,
                issuedByEmployeeId.Value,
                cancellationToken);

            return CreatedAtAction(
                nameof(IssuancesController.GetById),
                "Issuances",
                new { issuanceId = issuance.Id },
                issuance);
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

    [HttpGet("{id:guid}/issuances")]
    [Authorize(Policy = "permission:requisitions.issuances.read")]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<RequisitionIssuanceResponse>),
        StatusCodes.Status200OK)]
    public async Task<
        ActionResult<IReadOnlyCollection<RequisitionIssuanceResponse>>>
        GetIssuances(
            Guid id,
            CancellationToken cancellationToken)
    {
        var issuances = await _issuanceService.GetByRequisitionIdAsync(
            id,
            cancellationToken);

        return Ok(issuances);
    }

    private Guid? GetEmployeeId()
    {
        var value = User.FindFirst("employeeId")?.Value;

        return Guid.TryParse(value, out var id) ? id : null;
    }
}
