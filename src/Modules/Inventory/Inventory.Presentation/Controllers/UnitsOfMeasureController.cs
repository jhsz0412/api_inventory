using Inventory.Application.DTOs;
using Inventory.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Presentation.Controllers;

[ApiController]
[Route("api/inventory/units-of-measure")]
public sealed class UnitsOfMeasureController : ControllerBase
{
    [HttpGet("export")]
    [Authorize(Policy = "permission:inventory.units.read")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> Export(
        [FromServices] InventorySpreadsheetService spreadsheet,
        [FromQuery] string? search,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        InventorySpreadsheetActions.ExportAsync(
            this, spreadsheet, InventoryWorksheet.UnitsOfMeasure, new(search, status, null), cancellationToken);

    [HttpGet("import-template")]
    [Authorize(Policy = "permission:inventory.units.read")]
    [Authorize(Policy = "permission:inventory.units.create")]
    [Authorize(Policy = "permission:inventory.units.update")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult DownloadImportTemplate([FromServices] InventorySpreadsheetService spreadsheet) =>
        InventorySpreadsheetActions.Template(this, spreadsheet, InventoryWorksheet.UnitsOfMeasure);

    [HttpPost("import")]
    [Authorize(Policy = "permission:inventory.units.read")]
    [Authorize(Policy = "permission:inventory.units.create")]
    [Authorize(Policy = "permission:inventory.units.update")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(InventorySpreadsheetImportResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Import(
        [FromServices] InventorySpreadsheetService spreadsheet,
        IFormFile? file,
        CancellationToken cancellationToken) =>
        InventorySpreadsheetActions.ImportAsync(this, spreadsheet, InventoryWorksheet.UnitsOfMeasure, file, cancellationToken);

    private readonly IInventoryService _inventoryService;

    public UnitsOfMeasureController(IInventoryService inventoryService)
    {
        _inventoryService = inventoryService;
    }

    [HttpGet]
    [Authorize(Policy = "permission:inventory.units.read")]
    public async Task<IActionResult> GetUnitsOfMeasure(
        CancellationToken cancellationToken)
    {
        try
        {
            var units = await _inventoryService.GetUnitsOfMeasureAsync(
                cancellationToken);

            return Ok(units);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "permission:inventory.units.read")]
    public async Task<IActionResult> GetUnitOfMeasureById(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var unit = await _inventoryService.GetUnitOfMeasureByIdAsync(
                id, cancellationToken);

            return unit is null ? NotFound() : Ok(unit);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [HttpPost]
    [Authorize(Policy = "permission:inventory.units.create")]
    public async Task<IActionResult> CreateUnitOfMeasure(
        [FromBody] CreateUnitOfMeasureRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var unit = await _inventoryService.CreateUnitOfMeasureAsync(
                request,
                cancellationToken);

            return CreatedAtAction(
                nameof(GetUnitOfMeasureById),
                new { id = unit.Id },
                unit);
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "permission:inventory.units.update")]
    public async Task<IActionResult> UpdateUnitOfMeasure(
        Guid id,
        [FromBody] UpdateUnitOfMeasureRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var unit = await _inventoryService.UpdateUnitOfMeasureAsync(
                id, request, cancellationToken);

            return unit is null ? NotFound() : Ok(unit);
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "permission:inventory.units.delete")]
    public async Task<IActionResult> DeleteUnitOfMeasure(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var deleted = await _inventoryService.DeleteUnitOfMeasureAsync(
                id, cancellationToken);

            return deleted ? NoContent() : NotFound();
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
