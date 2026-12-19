using Approvals.Application.DTOs.Workflows;
using Approvals.Application.Exceptions;
using Approvals.Application.Interfaces;
using Approvals.Domain.Enums;
using Approvals.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Approvals.Presentation.Controllers;

[ApiController]
[Route("api/approvals/workflows")]
[Authorize]
public sealed class ApprovalWorkflowsController(
    IApprovalWorkflowService workflowService) : ControllerBase
{
    [HttpGet("departments")]
    [Authorize(Policy = "permission:approvals.workflows.read")]
    [ProducesResponseType(typeof(IReadOnlyList<ApprovalWorkflowDepartmentOption>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetDepartmentOptions(CancellationToken cancellationToken) =>
        Ok(await workflowService.GetDepartmentOptionsAsync(cancellationToken));

    [HttpGet("approvers")]
    [Authorize(Policy = "permission:approvals.workflows.manage")]
    [ProducesResponseType(typeof(IReadOnlyList<ApprovalWorkflowApproverOption>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetApproverOptions(CancellationToken cancellationToken) =>
        Ok(await workflowService.GetApproverOptionsAsync(cancellationToken));

    [HttpPost]
    [Authorize(Policy = "permission:approvals.workflows.manage")]
    public async Task<IActionResult> Create(
        CreateApprovalWorkflowRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = GetEmployeeId();
        if (actorId is null) return Unauthorized();

        try
        {
            var result = await workflowService.CreateAsync(
                request, actorId.Value, cancellationToken);

            return CreatedAtAction(
                nameof(GetById), new { id = result.Id }, result);
        }
        catch (ApprovalConflictException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        catch (ApprovalAuthorizationException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (Exception exception)
            when (exception is ArgumentException or InvalidOperationException)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "permission:approvals.workflows.read")]
    public async Task<IActionResult> GetById(
        Guid id, CancellationToken cancellationToken)
    {
        var result = await workflowService.GetByIdAsync(id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("department/{departmentId:guid}")]
    [Authorize(Policy = "permission:approvals.workflows.read")]
    public async Task<IActionResult> GetByDepartment(
        Guid departmentId,
        [FromQuery] ApprovalType? approvalType,
        CancellationToken cancellationToken)
    {
        return Ok(await workflowService.GetByDepartmentAsync(
            departmentId, approvalType, cancellationToken));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "permission:approvals.workflows.manage")]
    public async Task<IActionResult> Update(
        Guid id,
        UpdateApprovalWorkflowRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = GetEmployeeId();
        if (actorId is null) return Unauthorized();

        try
        {
            return Ok(await workflowService.UpdateAsync(
                id, request, actorId.Value, cancellationToken));
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (ApprovalConflictException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        catch (ApprovalAuthorizationException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (Exception exception)
            when (exception is ArgumentException or InvalidOperationException)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [HttpPatch("{id:guid}/status")]
    [Authorize(Policy = "permission:approvals.workflows.manage")]
    public async Task<IActionResult> SetStatus(
        Guid id,
        SetApprovalWorkflowStatusRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = GetEmployeeId();
        if (actorId is null) return Unauthorized();

        try
        {
            return Ok(await workflowService.SetStatusAsync(
                id, request, actorId.Value, cancellationToken));
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
        catch (ApprovalConflictException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        catch (ApprovalAuthorizationException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (Exception exception)
            when (exception is ArgumentException or InvalidOperationException)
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
