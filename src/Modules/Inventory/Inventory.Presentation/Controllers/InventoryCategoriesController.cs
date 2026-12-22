using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Presentation.Controllers;

[ApiController]
[Route("api/inventory/categories")]
public sealed class InventoryCategoriesController : ControllerBase
{
    [HttpGet("export")]
    [Authorize(Policy = "permission:inventory.categories.read")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> Export(
        [FromServices] InventorySpreadsheetService spreadsheet,
        [FromQuery] string? search,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        InventorySpreadsheetActions.ExportAsync(
            this, spreadsheet, InventoryWorksheet.Categories, new(search, status, null), cancellationToken);

    [HttpGet("import-template")]
    [Authorize(Policy = "permission:inventory.categories.read")]
    [Authorize(Policy = "permission:inventory.categories.create")]
    [Authorize(Policy = "permission:inventory.categories.update")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult DownloadImportTemplate([FromServices] InventorySpreadsheetService spreadsheet) =>
        InventorySpreadsheetActions.Template(this, spreadsheet, InventoryWorksheet.Categories);

    [HttpPost("import")]
    [Authorize(Policy = "permission:inventory.categories.read")]
    [Authorize(Policy = "permission:inventory.categories.create")]
    [Authorize(Policy = "permission:inventory.categories.update")]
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
        InventorySpreadsheetActions.ImportAsync(this, spreadsheet, InventoryWorksheet.Categories, file, cancellationToken);

    private readonly IInventoryService _inventoryService;

    public InventoryCategoriesController(IInventoryService inventoryService)
    {
        _inventoryService = inventoryService;
    }

    [Authorize(Policy = "permission:inventory.categories.read")]
    [HttpGet]
    public async Task<IActionResult> GetCategories(
        CancellationToken cancellationToken)
    {
        try
        {
            var categories = await _inventoryService.GetCategoriesAsync(
                cancellationToken);

            return Ok(categories);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [Authorize(Policy = "permission:inventory.categories.read")]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetCategoryById(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var category = await _inventoryService.GetCategoryByIdAsync(
                id, cancellationToken);

            return category is null ? NotFound() : Ok(category);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [Authorize(Policy = "permission:inventory.categories.create")]
    [HttpPost]
    public async Task<IActionResult> CreateCategory(
        [FromBody] CreateInventoryCategoryRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var category = await _inventoryService.CreateCategoryAsync(
                request,
                cancellationToken);

            return CreatedAtAction(
                nameof(GetCategoryById),
                new { id = category.Id },
                category);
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

    [Authorize(Policy = "permission:inventory.categories.update")]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> UpdateCategory(
        Guid id,
        [FromBody] UpdateInventoryCategoryRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var category = await _inventoryService.UpdateCategoryAsync(
                id, request, cancellationToken);

            return category is null ? NotFound() : Ok(category);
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

    [Authorize(Policy = "permission:inventory.categories.delete")]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteCategory(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var deleted = await _inventoryService.DeleteCategoryAsync(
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
