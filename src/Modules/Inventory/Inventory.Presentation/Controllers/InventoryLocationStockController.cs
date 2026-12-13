using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Domain.Entities;
using Inventory.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Presentation.Controllers;

[ApiController]
[Route("api/inventory/location-stock")]
public sealed class InventoryLocationStockController : ControllerBase
{
    private readonly IInventoryService _inventoryService;

    public InventoryLocationStockController(
        IInventoryService inventoryService)
    {
        _inventoryService = inventoryService;
    }

    [Authorize(Policy = "permission:inventory.stock.read")]
    [HttpGet("{inventoryItemId:guid}/locations/{storageLocationId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetLocationStockBalance(
        Guid inventoryItemId,
        Guid storageLocationId,
        CancellationToken cancellationToken)
    {
        try
        {
            var balance = await _inventoryService.GetLocationStockBalanceAsync(
                inventoryItemId,
                storageLocationId,
                cancellationToken);

            if (balance is null)
            {
                return NotFound(new
                {
                    message = "No stock balance exists for this item at this location."
                });
            }

            return Ok(balance);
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
    }

    [Authorize(Policy = "permission:inventory.stock.read")]
    [HttpGet("{inventoryItemId:guid}/locations")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetLocationStockBalancesByItem(
        Guid inventoryItemId,
        CancellationToken cancellationToken)
    {
        try
        {
            var balances =
                await _inventoryService.GetLocationStockBalancesByItemIdAsync(
                    inventoryItemId,
                    cancellationToken);

            return Ok(balances);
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
    }

    [Authorize(Policy = "permission:inventory.stock.receive")]
    [HttpPost("receive")]
    [ProducesResponseType(typeof(InventoryLocationStockBalance), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ReceiveStockAtLocation(
        [FromBody] ReceiveStockAtLocationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var balance = await _inventoryService.ReceiveStockAtLocationAsync(
                request,
                cancellationToken);

            return Ok(balance);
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
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [Authorize(Policy = "permission:inventory.stock.issue")]
    [HttpPost("issue")]
    [ProducesResponseType(typeof(InventoryLocationStockBalance), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> IssueStockAtLocation(
        [FromBody] IssueStockAtLocationRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var balance = await _inventoryService.IssueStockAtLocationAsync(
                request,
                cancellationToken);

            return Ok(balance);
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
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    // A transfer removes stock from one location and adds it to another, so
    // it needs both the issue and the receive permission. Moving stock between
    // locations never creates or destroys stock.
    [Authorize(Policy = "permission:inventory.stock.issue")]
    [Authorize(Policy = "permission:inventory.stock.receive")]
    [HttpPost("transfer")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> TransferStockBetweenLocations(
        [FromBody] TransferStockRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            await _inventoryService.TransferStockBetweenLocationsAsync(
                request,
                cancellationToken);

            return NoContent();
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
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [Authorize(Policy = "permission:inventory.stock.read")]
    [HttpGet("{inventoryItemId:guid}/locations/{storageLocationId:guid}/transactions")]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<InventoryStockTransaction>),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLocationStockTransactions(
        Guid inventoryItemId,
        Guid storageLocationId,
        CancellationToken cancellationToken)
    {
        try
        {
            var transactions =
                await _inventoryService.GetLocationStockTransactionsAsync(
                    inventoryItemId,
                    storageLocationId,
                    cancellationToken);

            return Ok(transactions);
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
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }

    [Authorize(Policy = "permission:inventory.stock.read")]
    [HttpGet("{inventoryItemId:guid}/summary")]
    [ProducesResponseType(
        typeof(InventoryLocationStockSummaryResponse),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<InventoryLocationStockSummaryResponse>>
        GetInventoryLocationStockSummary(
            Guid inventoryItemId,
            CancellationToken cancellationToken)
    {
        try
        {
            var summary = await _inventoryService
                .GetInventoryLocationStockSummaryAsync(
                    inventoryItemId,
                    cancellationToken);

            return Ok(summary);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
        catch (ArgumentNullException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
        }
    }

    [Authorize(Policy = "permission:inventory.stock.adjust")]
    [HttpPost("adjust")]
    [ProducesResponseType(
        typeof(InventoryLocationStockBalance),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<InventoryLocationStockBalance>>
        AdjustStockAtLocation(
            [FromBody] AdjustStockAtLocationRequest request,
            CancellationToken cancellationToken)
    {
        try
        {
            var balance = await _inventoryService
                .AdjustStockAtLocationAsync(
                    request,
                    cancellationToken);

            return Ok(balance);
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
            return BadRequest(new { message = exception.Message });
        }
    }
}
