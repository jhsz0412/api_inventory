using Approvals.Application.DTOs.Approvals;
using Approvals.Application.Exceptions;
using Approvals.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace InventoryManagement.Api.Integrations;

/// <summary>
/// The single official entry point for requisition approval decisions.
/// Every action goes through RequisitionApprovalCoordinator so the
/// requisition status and the approval process stay consistent.
/// </summary>
[ApiController]
[Route("api/requisitions")]
[Authorize]
public sealed class RequisitionApprovalController(
    RequisitionApprovalCoordinator coordinator) : ControllerBase
{
    [HttpPost("{id:guid}/submit")]
    [Authorize(Policy = "permission:requisitions.submit")]
    public async Task<IActionResult> Submit(
        Guid id,
        CancellationToken cancellationToken)
    {
        var actorId = GetEmployeeId();

        if (actorId is null)
            return Unauthorized();

        try
        {
            var result = await coordinator.SubmitAsync(
                id, actorId.Value, cancellationToken);

            return result is null ? NotFound() : Ok(result);
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (ApprovalConflictException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("{id:guid}/approve")]
    [Authorize(Policy = "permission:requisitions.approve")]
    public async Task<IActionResult> Approve(
        Guid id,
        [FromBody] ApprovalActionRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = GetEmployeeId();

        if (actorId is null)
            return Unauthorized();

        try
        {
            var result = await coordinator.ApproveAsync(
                id, actorId.Value, request, cancellationToken);

            return result is null ? NotFound() : Ok(result);
        }
        catch (ApprovalAuthorizationException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (ApprovalConflictException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("{id:guid}/reject")]
    [Authorize(Policy = "permission:requisitions.reject")]
    public async Task<IActionResult> Reject(
        Guid id,
        [FromBody] ApprovalActionRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = GetEmployeeId();

        if (actorId is null)
            return Unauthorized();

        try
        {
            var result = await coordinator.RejectAsync(
                id, actorId.Value, request, cancellationToken);

            return result is null ? NotFound() : Ok(result);
        }
        catch (ApprovalAuthorizationException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (ApprovalConflictException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPost("{id:guid}/return")]
    [Authorize(Policy = "permission:requisitions.reject")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReturnForRevision(
        Guid id,
        [FromBody] ApprovalActionRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = GetEmployeeId();

        if (actorId is null)
            return Unauthorized();

        try
        {
            var result = await coordinator.ReturnAsync(
                id, actorId.Value, request, cancellationToken);

            return result is null ? NotFound() : Ok(result);
        }
        catch (ApprovalAuthorizationException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (ApprovalConflictException exception)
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

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = "permission:requisitions.cancel")]
    [ProducesResponseType(typeof(Requisitions.Application.DTOs.RequisitionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        var actorId = GetEmployeeId();
        if (actorId is null)
            return Unauthorized();

        try
        {
            var result = await coordinator.CancelAsync(id, actorId.Value, cancellationToken);
            return result is null ? NotFound(new { message = "Requisition was not found." }) : Ok(result);
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (ApprovalConflictException exception)
        {
            return Conflict(new { message = exception.Message });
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
