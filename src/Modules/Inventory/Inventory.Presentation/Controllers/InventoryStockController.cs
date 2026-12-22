using Inventory.Application.DTOs;
using Inventory.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Presentation.Controllers;

[ApiController]
[Route("api/inventory/stock")]
public sealed class InventoryStockController : ControllerBase
{
    [HttpGet("export")]
    [Authorize(Policy = "permission:inventory.stock.read")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> Export(
        [FromServices] InventorySpreadsheetService spreadsheet,
        [FromQuery] string? search,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        InventorySpreadsheetActions.ExportAsync(
            this, spreadsheet, InventoryWorksheet.Stock, new(search, status, null), cancellationToken);

    [HttpGet("import-template")]
    [Authorize(Policy = "permission:inventory.stock.read")]
    [Authorize(Policy = "permission:inventory.stock.receive")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult DownloadImportTemplate([FromServices] InventorySpreadsheetService spreadsheet) =>
        InventorySpreadsheetActions.Template(this, spreadsheet, InventoryWorksheet.Stock);

    [HttpPost("import")]
    [Authorize(Policy = "permission:inventory.stock.read")]
    [Authorize(Policy = "permission:inventory.stock.receive")]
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
        InventorySpreadsheetActions.ImportAsync(this, spreadsheet, InventoryWorksheet.Stock, file, cancellationToken);

    private readonly IInventoryService _inventoryService;

    public InventoryStockController(IInventoryService inventoryService)
    {
        _inventoryService = inventoryService;
    }

    [Authorize(Policy = "permission:inventory.stock.read")]
    [HttpGet]
    public async Task<IActionResult> GetStockBalances(
        [FromQuery] Guid? inventoryItemId,
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        try
        {
            var balances =
                await _inventoryService.GetStockBalanceSummariesAsync(
                    inventoryItemId,
                    status,
                    cancellationToken);

            return Ok(balances);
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

    [Authorize(Policy = "permission:inventory.stock.read")]
    [HttpGet("by-barcode/{barcode}")]
    [ProducesResponseType(
        typeof(InventoryStockBalanceSummaryResponse),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetStockByBarcode(
        [FromRoute] string barcode,
        CancellationToken cancellationToken)
    {
        try
        {
            var summary = await _inventoryService.GetStockByBarcodeAsync(
                barcode,
                cancellationToken);

            return Ok(summary);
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
    }

    [Authorize(Policy = "permission:inventory.stock.receive")]
    [HttpPost]
    [ProducesResponseType(
        typeof(InventoryStockBalanceSummaryResponse),
        StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateStock(
        [FromBody] CreateStockRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var summary = await _inventoryService.CreateStockAsync(
                request,
                cancellationToken);

            return StatusCode(
                StatusCodes.Status201Created,
                summary);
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

    [Authorize(Policy = "permission:inventory.stock.read")]
    [HttpGet("{inventoryItemId:guid}")]
    public async Task<IActionResult> GetStockBalance(
        Guid inventoryItemId,
        CancellationToken cancellationToken)
    {
        try
        {
            var balance = await _inventoryService.GetStockBalanceOrEmptyAsync(
                inventoryItemId,
                cancellationToken);

            return balance is null ? NotFound() : Ok(balance);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [Authorize(Policy = "permission:inventory.stock.receive")]
    [HttpPost("{inventoryItemId:guid}/receive")]
    public async Task<IActionResult> ReceiveStock(
        Guid inventoryItemId,
        [FromBody] StockReceiptRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var balance = await _inventoryService.ReceiveStockAtLocationAsync(
                new ReceiveStockAtLocationRequest(
                    inventoryItemId,
                    request.StorageLocationId,
                    request.Quantity,
                    request.ReferenceNumber,
                    request.Remarks),
                cancellationToken);

            return Ok(balance);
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

    [Authorize(Policy = "permission:inventory.stock.issue")]
    [HttpPost("{inventoryItemId:guid}/issue")]
    public async Task<IActionResult> IssueStock(
        Guid inventoryItemId,
        [FromBody] StockIssueRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var balance = await _inventoryService.IssueStockAtLocationAsync(
                new IssueStockAtLocationRequest(
                    inventoryItemId,
                    request.StorageLocationId,
                    request.Quantity,
                    request.ReferenceNumber,
                    request.Remarks),
                cancellationToken);

            return Ok(balance);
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

    [Authorize(Policy = "permission:inventory.stock.read")]
    [HttpGet("{inventoryItemId:guid}/transactions")]
    public async Task<IActionResult> GetStockTransactions(
    Guid inventoryItemId,
    CancellationToken cancellationToken)
    {
        try
        {
            var transactions =
                await _inventoryService.GetStockTransactionsAsync(
                    inventoryItemId,
                    cancellationToken);

            return Ok(transactions);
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

    [Authorize(Policy = "permission:inventory.stock.adjust")]
    [HttpPost("{inventoryItemId:guid}/adjust")]
    public async Task<IActionResult> AdjustStock(
        Guid inventoryItemId,
        [FromBody] StockAdjustmentRequest request,
        CancellationToken cancellationToken)
        {
            try
            {
                var balance =
                    await _inventoryService.AdjustStockAtLocationAsync(
                        new AdjustStockAtLocationRequest(
                            inventoryItemId,
                            request.StorageLocationId,
                            request.NewQuantity,
                            request.Remarks),
                        cancellationToken);

                return Ok(balance);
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
}

public sealed record StockReceiptRequest(
    Guid StorageLocationId,
    decimal Quantity,
    string ReferenceNumber,
    string? Remarks = null);

public sealed record StockIssueRequest(
    Guid StorageLocationId,
    decimal Quantity,
    string? ReferenceNumber = null,
    string? Remarks = null);

public sealed record StockAdjustmentRequest(
    Guid StorageLocationId,
    decimal NewQuantity,
    string Remarks);
