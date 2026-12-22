using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Organization.Application.DTOs.Directory;
using Organization.Application.Services.Directory;
using Organization.Domain.Entities;
using Organization.Application.DTOs.Groups;
using Organization.Application.Services.Groups;

namespace Organization.Presentation.Controllers;

[ApiController]
[Route("api/groups")]
[Authorize]
public sealed class GroupsController(
    IGroupService groupService) : ControllerBase
{
    [HttpGet("export")]
    [Authorize(Policy = "permission:groups.read")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> Export(
        [FromServices] DirectorySpreadsheetService<Group> spreadsheet,
        [FromQuery] string? search,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        DirectorySpreadsheetActions.ExportAsync(this, spreadsheet, search, status, cancellationToken);

    [HttpGet("import-template")]
    [Authorize(Policy = "permission:groups.manage")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult DownloadImportTemplate(
        [FromServices] DirectorySpreadsheetService<Group> spreadsheet) =>
        DirectorySpreadsheetActions.Template(this, spreadsheet);

    [HttpPost("import")]
    [Authorize(Policy = "permission:groups.manage")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(DirectoryImportResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Import(
        [FromServices] DirectorySpreadsheetService<Group> spreadsheet,
        IFormFile? file,
        CancellationToken cancellationToken) =>
        DirectorySpreadsheetActions.ImportAsync(this, spreadsheet, file, cancellationToken);

    [HttpGet]
    [Authorize(Policy = "permission:groups.read")]
    public async Task<IActionResult> GetAll(
        CancellationToken cancellationToken)
    {
        var groups = await groupService.GetAllAsync(cancellationToken);
        return Ok(groups);
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "permission:groups.read")]
    public async Task<IActionResult> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var group = await groupService.GetByIdAsync(
            id, cancellationToken);

        return group is null ? NotFound() : Ok(group);
    }

    [HttpPost]
    [Authorize(Policy = "permission:groups.manage")]
    public async Task<IActionResult> Create(
        [FromBody] CreateGroupRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var group = await groupService.CreateAsync(
                request, cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = group.Id },
                group);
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

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "permission:groups.manage")]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateGroupRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var group = await groupService.UpdateAsync(
                id, request, cancellationToken);

            return group is null ? NotFound() : Ok(group);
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

    [HttpPatch("{id:guid}/status")]
    [Authorize(Policy = "permission:groups.manage")]
    public async Task<IActionResult> UpdateStatus(
        Guid id,
        [FromBody] UpdateGroupStatusRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await groupService.SetStatusAsync(
            id, request.IsActive, cancellationToken);

        return updated ? NoContent() : NotFound();
    }

    public sealed record UpdateGroupStatusRequest(bool IsActive);
}
