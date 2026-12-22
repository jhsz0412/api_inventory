using Inventory.Application.DTOs;
using Inventory.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Presentation.Controllers;

[ApiController]
[Route("api/inventory/storage-locations")]
public sealed class StorageLocationsController : ControllerBase
{
    [HttpGet("export")]
    [Authorize(Policy = "permission:inventory.storage-locations.read")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> Export(
        [FromServices] InventorySpreadsheetService spreadsheet,
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] string? warehouseCode,
        CancellationToken cancellationToken) =>
        InventorySpreadsheetActions.ExportAsync(
            this, spreadsheet, InventoryWorksheet.StorageLocations, new(search, status, warehouseCode), cancellationToken);

    [HttpGet("import-template")]
    [Authorize(Policy = "permission:inventory.storage-locations.read")]
    [Authorize(Policy = "permission:inventory.storage-locations.create")]
    [Authorize(Policy = "permission:inventory.storage-locations.update")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult DownloadImportTemplate([FromServices] InventorySpreadsheetService spreadsheet) =>
        InventorySpreadsheetActions.Template(this, spreadsheet, InventoryWorksheet.StorageLocations);

    [HttpPost("import")]
    [Authorize(Policy = "permission:inventory.storage-locations.read")]
    [Authorize(Policy = "permission:inventory.storage-locations.create")]
    [Authorize(Policy = "permission:inventory.storage-locations.update")]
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
        InventorySpreadsheetActions.ImportAsync(this, spreadsheet, InventoryWorksheet.StorageLocations, file, cancellationToken);

    private readonly IInventoryService _inventoryService;

    public StorageLocationsController(
        IInventoryService inventoryService)
    {
        _inventoryService = inventoryService;
    }

    [HttpPost]
    [Authorize(Policy = "permission:inventory.storage-locations.create")]
    public async Task<IActionResult> Create(
        [FromBody] CreateStorageLocationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var location =
                await _inventoryService.CreateStorageLocationAsync(
                    request, cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = location.Id },
                location);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpGet]
    [Authorize(Policy = "permission:inventory.storage-locations.read")]
    public async Task<IActionResult> GetAll(
        [FromQuery] Guid? warehouseId,
        CancellationToken cancellationToken)
    {
        try
        {
            var locations =
                await _inventoryService.GetStorageLocationsAsync(
                    warehouseId, cancellationToken);

            return Ok(locations);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("warehouse/{warehouseId:guid}")]
    [Authorize(Policy = "permission:inventory.storage-locations.read")]
    public async Task<IActionResult> GetByWarehouse(
        Guid warehouseId,
        CancellationToken cancellationToken)
    {
        try
        {
            var locations =
                await _inventoryService
                    .GetStorageLocationsByWarehouseIdAsync(
                        warehouseId, cancellationToken);

            return Ok(locations);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "permission:inventory.storage-locations.read")]
    public async Task<IActionResult> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var location =
                await _inventoryService.GetStorageLocationByIdAsync(
                    id, cancellationToken);

            return location is null ? NotFound() : Ok(location);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "permission:inventory.storage-locations.update")]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateStorageLocationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var location =
                await _inventoryService.UpdateStorageLocationAsync(
                    id, request, cancellationToken);

            return location is null ? NotFound() : Ok(location);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPatch("{id:guid}/status")]
    [Authorize(Policy = "permission:inventory.storage-locations.manage")]
    public async Task<IActionResult> SetActiveStatus(
        Guid id,
        [FromBody] SetStorageLocationStatusRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var location =
                await _inventoryService.SetStorageLocationActiveStatusAsync(
                    id, request.IsActive, cancellationToken);

            return location is null ? NotFound() : Ok(location);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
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

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "permission:inventory.storage-locations.delete")]
    public async Task<IActionResult> Delete(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var deleted = await _inventoryService.DeleteStorageLocationAsync(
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

public sealed record SetStorageLocationStatusRequest(bool IsActive);
