using Inventory.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Presentation.Controllers;

[ApiController]
[Route("api/inventory/stock-card")]
public sealed class InventoryStockCardController : ControllerBase
{
    private readonly IInventoryService _inventoryService;

    public InventoryStockCardController(IInventoryService inventoryService)
    {
        _inventoryService = inventoryService;
    }

    [Authorize(Policy = "permission:inventory.stock-card.read")]
    [HttpGet]
    public async Task<IActionResult> GetStockCard(
        [FromQuery] Guid? inventoryItemId,
        [FromQuery] string? stockNumber,
        [FromQuery] DateTime? startDate,
        [FromQuery] DateTime? endDate,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var stockCard = await _inventoryService.GetStockCardAsync(
                inventoryItemId,
                stockNumber,
                startDate,
                endDate,
                page,
                pageSize,
                cancellationToken);

            return Ok(stockCard);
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
}
