using Fulfillment.Application.DTOs;
using Fulfillment.Application.Exceptions;
using Fulfillment.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Fulfillment.Presentation.Controllers;

[ApiController]
[Route("api/fulfillment")]
[Authorize(Policy = "permission:fulfillment.read")]
public sealed class FulfillmentController(
    IFulfillmentService fulfillmentService) : ControllerBase
{
    [HttpGet("dashboard")]
    [Authorize(Policy = "permission:fulfillment.read")]
    [ProducesResponseType(typeof(FulfillmentDashboardResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<FulfillmentDashboardResponse>> GetDashboard(
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await fulfillmentService.GetDashboardAsync(cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [HttpGet("queue")]
    [Authorize(Policy = "permission:fulfillment.read")]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<FulfillmentQueueItemResponse>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<
        ActionResult<IReadOnlyCollection<FulfillmentQueueItemResponse>>>
        GetQueue(CancellationToken cancellationToken)
    {
        try
        {
            var queue = await fulfillmentService.GetQueueAsync(cancellationToken);
            return Ok(queue);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [HttpGet("by-requisition/{requisitionId:guid}")]
    [Authorize(Policy = "permission:fulfillment.read")]
    [ProducesResponseType(typeof(FulfillmentDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<FulfillmentDetailsResponse>> GetByRequisitionId(
        Guid requisitionId,
        CancellationToken cancellationToken)
    {
        try
        {
            var details = await fulfillmentService.GetByRequisitionIdAsync(
                requisitionId,
                cancellationToken);

            return details is null ? NotFound() : Ok(details);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "permission:fulfillment.read")]
    [ProducesResponseType(typeof(FulfillmentDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<FulfillmentDetailsResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var details = await fulfillmentService.GetByIdAsync(id, cancellationToken);

            return details is null ? NotFound() : Ok(details);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [HttpGet("{id:guid}/history")]
    [Authorize(Policy = "permission:fulfillment.read")]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<FulfillmentEventResponse>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyCollection<FulfillmentEventResponse>>>
        GetHistory(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var history = await fulfillmentService.GetHistoryAsync(
                id,
                cancellationToken);

            return Ok(history);
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [HttpPost("requisitions/{requisitionId:guid}/accept")]
    [Authorize(Policy = "permission:fulfillment.accept")]
    [ProducesResponseType(typeof(FulfillmentDetailsResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<FulfillmentDetailsResponse>> Accept(
        Guid requisitionId,
        CancellationToken cancellationToken)
    {
        var employeeId = GetEmployeeId();

        if (employeeId is null)
            return Unauthorized();

        try
        {
            var details = await fulfillmentService.AcceptAsync(
                requisitionId,
                employeeId.Value,
                cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = details.FulfillmentId },
                details);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPut("{id:guid}/items/{requisitionItemId:guid}/preparation")]
    [Authorize(Policy = "permission:fulfillment.prepare")]
    [ProducesResponseType(typeof(FulfillmentDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FulfillmentDetailsResponse>> Prepare(
        Guid id,
        Guid requisitionItemId,
        [FromBody] PrepareFulfillmentItemRequest request,
        CancellationToken cancellationToken)
    {
        var employeeId = GetEmployeeId();

        if (employeeId is null)
            return Unauthorized();

        try
        {
            var details = await fulfillmentService.PrepareAsync(
                id,
                requisitionItemId,
                request,
                employeeId.Value,
                cancellationToken);

            return Ok(details);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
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

    [HttpPut("{id:guid}/items/{requisitionItemId:guid}/allocation")]
    [Authorize(Policy = "permission:fulfillment.prepare")]
    [ProducesResponseType(typeof(FulfillmentDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FulfillmentDetailsResponse>> Allocate(
        Guid id,
        Guid requisitionItemId,
        [FromBody] AllocateFulfillmentItemRequest request,
        CancellationToken cancellationToken)
    {
        var employeeId = GetEmployeeId();

        if (employeeId is null)
            return Unauthorized();

        try
        {
            var details = await fulfillmentService.AllocateAsync(
                id,
                requisitionItemId,
                request,
                employeeId.Value,
                cancellationToken);

            return Ok(details);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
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

    [HttpPost("{id:guid}/packages")]
    [Authorize(Policy = "permission:fulfillment.prepare")]
    [ProducesResponseType(typeof(FulfillmentDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<FulfillmentDetailsResponse>> CreatePackage(
        Guid id,
        [FromBody] CreateFulfillmentPackageRequest request,
        CancellationToken cancellationToken)
    {
        var employeeId = GetEmployeeId();

        if (employeeId is null)
            return Unauthorized();

        try
        {
            var details = await fulfillmentService.CreatePackageAsync(
                id,
                request,
                employeeId.Value,
                cancellationToken);

            return Ok(details);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (FulfillmentConflictException exception)
        {
            return Conflict(new { message = exception.Message });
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

    [HttpGet("{id:guid}/documents/picking")]
    [Authorize(Policy = "permission:fulfillment.read")]
    [ProducesResponseType(typeof(FulfillmentPickingDocumentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FulfillmentPickingDocumentResponse>> GetPickingDocument(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await fulfillmentService.GetPickingDocumentAsync(
                id,
                cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
    }

    [HttpGet("{id:guid}/documents/packing")]
    [Authorize(Policy = "permission:fulfillment.read")]
    [ProducesResponseType(typeof(FulfillmentPackingDocumentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FulfillmentPackingDocumentResponse>> GetPackingDocument(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await fulfillmentService.GetPackingDocumentAsync(
                id,
                cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
    }

    [HttpPost("{id:guid}/verify")]
    [Authorize(Policy = "permission:fulfillment.verify")]
    [ProducesResponseType(typeof(FulfillmentDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FulfillmentDetailsResponse>> Verify(
        Guid id,
        [FromBody] VerifyFulfillmentRequest? request,
        CancellationToken cancellationToken)
    {
        var employeeId = GetEmployeeId();

        if (employeeId is null)
            return Unauthorized();

        try
        {
            var details = await fulfillmentService.VerifyAsync(
                id,
                request ?? new VerifyFulfillmentRequest(),
                employeeId.Value,
                cancellationToken);

            return Ok(details);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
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

    [HttpPost("{id:guid}/issue")]
    [Authorize(Policy = "permission:fulfillment.issue")]
    [ProducesResponseType(typeof(FulfillmentDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<FulfillmentDetailsResponse>> Issue(
        Guid id,
        [FromBody] IssueFulfillmentRequest request,
        CancellationToken cancellationToken)
    {
        var employeeId = GetEmployeeId();

        if (employeeId is null)
            return Unauthorized();

        try
        {
            var details = await fulfillmentService.IssueAsync(
                id,
                request,
                employeeId.Value,
                cancellationToken);

            return Ok(details);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (FulfillmentConflictException exception)
        {
            return Conflict(new { message = exception.Message });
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

    [HttpPost("{id:guid}/receive")]
    [Authorize(Policy = "permission:fulfillment.receive")]
    [ProducesResponseType(typeof(FulfillmentDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FulfillmentDetailsResponse>> Receive(
        Guid id,
        [FromBody] ReceiveFulfillmentRequest request,
        CancellationToken cancellationToken)
    {
        var employeeId = GetEmployeeId();

        if (employeeId is null)
            return Unauthorized();

        try
        {
            var details = await fulfillmentService.ReceiveAsync(
                id,
                request,
                employeeId.Value,
                cancellationToken);

            return Ok(details);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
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

    [HttpPost("{id:guid}/hold")]
    [Authorize(Policy = "permission:fulfillment.prepare")]
    [ProducesResponseType(typeof(FulfillmentDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FulfillmentDetailsResponse>> Hold(
        Guid id,
        [FromBody] HoldFulfillmentRequest request,
        CancellationToken cancellationToken)
    {
        return await ExecuteTransitionAsync(
            () => fulfillmentService.PlaceOnHoldAsync(
                id,
                request,
                GetEmployeeId() ?? Guid.Empty,
                cancellationToken));
    }

    [HttpPost("{id:guid}/resume")]
    [Authorize(Policy = "permission:fulfillment.prepare")]
    [ProducesResponseType(typeof(FulfillmentDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FulfillmentDetailsResponse>> Resume(
        Guid id,
        CancellationToken cancellationToken)
    {
        return await ExecuteTransitionAsync(
            () => fulfillmentService.ResumeAsync(
                id,
                GetEmployeeId() ?? Guid.Empty,
                cancellationToken));
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = "permission:fulfillment.accept")]
    [ProducesResponseType(typeof(FulfillmentDetailsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FulfillmentDetailsResponse>> Cancel(
        Guid id,
        [FromBody] HoldFulfillmentRequest request,
        CancellationToken cancellationToken)
    {
        return await ExecuteTransitionAsync(
            () => fulfillmentService.CancelAsync(
                id,
                request,
                GetEmployeeId() ?? Guid.Empty,
                cancellationToken));
    }

    [HttpGet("warehouses")]
    [Authorize(Policy = "permission:fulfillment.read")]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<FulfillmentWarehouseResponse>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyCollection<FulfillmentWarehouseResponse>>>
        GetWarehouses(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await fulfillmentService.GetWarehousesAsync(cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [HttpGet("warehouses/{warehouseId:guid}/storage-locations")]
    [Authorize(Policy = "permission:fulfillment.read")]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<FulfillmentStorageLocationResponse>),
        StatusCodes.Status200OK)]
    public async Task<
        ActionResult<IReadOnlyCollection<FulfillmentStorageLocationResponse>>>
        GetStorageLocations(Guid warehouseId, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await fulfillmentService.GetStorageLocationsAsync(
                warehouseId,
                cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [HttpGet("availability/{inventoryItemId:guid}")]
    [Authorize(Policy = "permission:fulfillment.read")]
    [ProducesResponseType(typeof(FulfillmentAvailabilityResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<FulfillmentAvailabilityResponse>> GetAvailability(
        Guid inventoryItemId,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await fulfillmentService.GetAvailabilityAsync(
                inventoryItemId,
                cancellationToken));
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    private async Task<ActionResult<FulfillmentDetailsResponse>>
        ExecuteTransitionAsync(
            Func<Task<FulfillmentDetailsResponse>> action)
    {
        if (GetEmployeeId() is null)
            return Unauthorized();

        try
        {
            return Ok(await action());
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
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

    private Guid? GetEmployeeId()
    {
        var value = User.FindFirst("employeeId")?.Value;

        return Guid.TryParse(value, out var id) ? id : null;
    }
}
