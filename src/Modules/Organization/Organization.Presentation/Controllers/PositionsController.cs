using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Organization.Application.DTOs.Directory;
using Organization.Application.Services.Directory;
using Organization.Domain.Entities;
using Organization.Application.DTOs.Positions;
using Organization.Application.Services.Positions;

namespace Organization.Presentation.Controllers;

[ApiController]
[Route("api/positions")]
[Authorize]
public sealed class PositionsController(
    IPositionService positionService) : ControllerBase
{
    [HttpGet("export")]
    [Authorize(Policy = "permission:positions.read")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> Export(
        [FromServices] DirectorySpreadsheetService<Position> spreadsheet,
        [FromQuery] string? search,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        DirectorySpreadsheetActions.ExportAsync(this, spreadsheet, search, status, cancellationToken);

    [HttpGet("import-template")]
    [Authorize(Policy = "permission:positions.manage")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult DownloadImportTemplate(
        [FromServices] DirectorySpreadsheetService<Position> spreadsheet) =>
        DirectorySpreadsheetActions.Template(this, spreadsheet);

    [HttpPost("import")]
    [Authorize(Policy = "permission:positions.manage")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(DirectoryImportResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Import(
        [FromServices] DirectorySpreadsheetService<Position> spreadsheet,
        IFormFile? file,
        CancellationToken cancellationToken) =>
        DirectorySpreadsheetActions.ImportAsync(this, spreadsheet, file, cancellationToken);

    [HttpGet]
    [Authorize(Policy = "permission:positions.read")]
    public async Task<IActionResult> GetAll(
        CancellationToken cancellationToken)
    {
        var positions = await positionService.GetAllAsync(
            cancellationToken);

        return Ok(positions);
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "permission:positions.read")]
    public async Task<IActionResult> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var position = await positionService.GetByIdAsync(
            id, cancellationToken);

        return position is null ? NotFound() : Ok(position);
    }

    [HttpPost]
    [Authorize(Policy = "permission:positions.manage")]
    public async Task<IActionResult> Create(
        [FromBody] CreatePositionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var position = await positionService.CreateAsync(
                request, cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = position.Id },
                position);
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
    [Authorize(Policy = "permission:positions.manage")]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdatePositionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var position = await positionService.UpdateAsync(
                id, request, cancellationToken);

            return position is null ? NotFound() : Ok(position);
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
    [Authorize(Policy = "permission:positions.manage")]
    public async Task<IActionResult> UpdateStatus(
        Guid id,
        [FromBody] UpdatePositionStatusRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await positionService.SetStatusAsync(
            id, request.IsActive, cancellationToken);

        return updated ? NoContent() : NotFound();
    }

    public sealed record UpdatePositionStatusRequest(bool IsActive);
}
