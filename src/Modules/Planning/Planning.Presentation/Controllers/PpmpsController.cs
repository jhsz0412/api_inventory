using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Planning.Application.Contracts;
using Planning.Application.DTOs.Ppmps;

namespace Planning.Presentation.Controllers;

[ApiController]
[Route("api/planning/ppmps")]
public sealed class PpmpsController(
    IPpmpService ppmpService,
    IPpmpApprovalCoordinator approvalCoordinator) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = "permission:planning.ppmp.read")]
    public async Task<ActionResult<IReadOnlyList<PpmpResponse>>> GetAll(
        [FromQuery] Guid? fiscalYearId,
        [FromQuery] Guid? departmentId,
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        try
        {
            var ppmps = await ppmpService.GetAllAsync(
                new PpmpFilterRequest(fiscalYearId, departmentId, status),
                cancellationToken);

            return Ok(ppmps);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "permission:planning.ppmp.read")]
    public async Task<ActionResult<PpmpResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var ppmp = await ppmpService.GetByIdAsync(id, cancellationToken);

        return ppmp is null ? NotFound() : Ok(ppmp);
    }

    [HttpPost]
    [Authorize(Policy = "permission:planning.ppmp.create")]
    public async Task<ActionResult<PpmpResponse>> Create(
        [FromBody] CreatePpmpRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var ppmp = await ppmpService.CreateAsync(
                request, GetEmployeeId(), cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = ppmp.Id },
                ppmp);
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
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "permission:planning.ppmp.update")]
    public async Task<ActionResult<PpmpResponse>> Update(
        Guid id,
        [FromBody] UpdatePpmpRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var ppmp = await ppmpService.UpdateAsync(
                id, request, GetEmployeeId(), cancellationToken);

            return ppmp is null ? NotFound() : Ok(ppmp);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpPost("{id:guid}/submit")]
    [Authorize(Policy = "permission:planning.ppmp.submit")]
    public async Task<ActionResult<PpmpResponse>> Submit(
        Guid id,
        [FromBody] PpmpApprovalActionRequest? request,
        CancellationToken cancellationToken)
    {
        var actorId = GetEmployeeId();
        if (actorId is null) return Unauthorized();

        return await ExecuteStateTransitionAsync(
            () => approvalCoordinator.SubmitAsync(
                id, actorId.Value, request?.Comments, cancellationToken));
    }

    [HttpPost("{id:guid}/approve")]
    [Authorize(Policy = "permission:planning.ppmp.approve")]
    public async Task<ActionResult<PpmpResponse>> Approve(
        Guid id,
        [FromBody] PpmpApprovalActionRequest? request,
        CancellationToken cancellationToken)
    {
        var actorId = GetEmployeeId();
        if (actorId is null) return Unauthorized();

        return await ExecuteStateTransitionAsync(
            () => approvalCoordinator.ApproveAsync(
                id, actorId.Value, request?.Comments, cancellationToken));
    }

    [HttpPost("{id:guid}/return-for-revision")]
    [Authorize(Policy = "permission:planning.ppmp.return")]
    public async Task<ActionResult<PpmpResponse>> ReturnForRevision(
        Guid id,
        [FromBody] PpmpApprovalActionRequest? request,
        CancellationToken cancellationToken)
    {
        var actorId = GetEmployeeId();
        if (actorId is null) return Unauthorized();

        return await ExecuteStateTransitionAsync(
            () => approvalCoordinator.ReturnForRevisionAsync(
                id, actorId.Value, request?.Comments, cancellationToken));
    }

    [HttpPost("{id:guid}/reject")]
    [Authorize(Policy = "permission:planning.ppmp.reject")]
    public async Task<ActionResult<PpmpResponse>> Reject(
        Guid id,
        [FromBody] PpmpApprovalActionRequest? request,
        CancellationToken cancellationToken)
    {
        var actorId = GetEmployeeId();
        if (actorId is null) return Unauthorized();

        return await ExecuteStateTransitionAsync(
            () => approvalCoordinator.RejectAsync(
                id, actorId.Value, request?.Comments, cancellationToken));
    }

    [HttpPost("{id:guid}/items")]
    [Authorize(Policy = "permission:planning.ppmp.update")]
    public async Task<ActionResult<PpmpResponse>> AddItem(
        Guid id,
        [FromBody] AddPpmpItemRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var ppmp = await ppmpService.AddItemAsync(
                id, request, GetEmployeeId(), cancellationToken);

            return ppmp is null ? NotFound() : Ok(ppmp);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpGet("{id:guid}/items")]
    [Authorize(Policy = "permission:planning.ppmp.read")]
    public async Task<ActionResult<IReadOnlyCollection<PpmpItemResponse>>> GetItems(
        Guid id,
        CancellationToken cancellationToken)
    {
        var ppmp = await ppmpService.GetByIdAsync(id, cancellationToken);

        return ppmp is null ? NotFound() : Ok(ppmp.Items);
    }

    [HttpPut("{id:guid}/items/{itemId:guid}")]
    [Authorize(Policy = "permission:planning.ppmp.update")]
    public async Task<ActionResult<PpmpResponse>> UpdateItem(
        Guid id,
        Guid itemId,
        [FromBody] UpdatePpmpItemRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var ppmp = await ppmpService.UpdateItemAsync(
                id, itemId, request, GetEmployeeId(), cancellationToken);

            return ppmp is null ? NotFound() : Ok(ppmp);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpDelete("{id:guid}/items/{itemId:guid}")]
    [Authorize(Policy = "permission:planning.ppmp.update")]
    public async Task<ActionResult<PpmpResponse>> RemoveItem(
        Guid id,
        Guid itemId,
        CancellationToken cancellationToken)
    {
        try
        {
            var ppmp = await ppmpService.RemoveItemAsync(
                id, itemId, GetEmployeeId(), cancellationToken);

            return ppmp is null ? NotFound() : Ok(ppmp);
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpGet("{id:guid}/utilization")]
    [Authorize(Policy = "permission:planning.ppmp.utilization.read")]
    public async Task<ActionResult<PpmpUtilizationResponse>> GetUtilization(
        Guid id,
        CancellationToken cancellationToken)
    {
        var utilization = await ppmpService.GetUtilizationAsync(
            id, cancellationToken);

        return utilization is null ? NotFound() : Ok(utilization);
    }

    [HttpGet("{id:guid}/utilization/items/{itemId:guid}")]
    [Authorize(Policy = "permission:planning.ppmp.utilization.read")]
    public async Task<ActionResult<PpmpItemUtilizationResponse>>
        GetItemUtilization(
            Guid id,
            Guid itemId,
            CancellationToken cancellationToken)
    {
        var utilization = await ppmpService.GetItemUtilizationAsync(
            id, itemId, cancellationToken);

        return utilization is null ? NotFound() : Ok(utilization);
    }

    private async Task<ActionResult<PpmpResponse>> ExecuteStateTransitionAsync(
        Func<Task<PpmpResponse?>> action)
    {
        try
        {
            var ppmp = await action();

            return ppmp is null ? NotFound() : Ok(ppmp);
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
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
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
