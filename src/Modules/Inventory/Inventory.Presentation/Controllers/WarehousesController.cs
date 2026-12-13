using Inventory.Application.DTOs;
using Inventory.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Presentation.Controllers;

[ApiController]
[Route("api/inventory/warehouses")]
public sealed class WarehousesController : ControllerBase
{
    private readonly IInventoryService _inventoryService;

    public WarehousesController(IInventoryService inventoryService)
    {
        _inventoryService = inventoryService;
    }

    [HttpPost]
    [Authorize(Policy = "permission:inventory.warehouses.create")]
    public async Task<IActionResult> Create(
        [FromBody] CreateWarehouseRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var warehouse =
                await _inventoryService.CreateWarehouseAsync(
                    request, cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = warehouse.Id },
                warehouse);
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
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpGet]
    [Authorize(Policy = "permission:inventory.warehouses.read")]
    public async Task<IActionResult> GetAll(
        CancellationToken cancellationToken)
    {
        try
        {
            var warehouses =
                await _inventoryService.GetWarehousesAsync(
                    cancellationToken);

            return Ok(warehouses);
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new { message = exception.Message });
        }
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "permission:inventory.warehouses.read")]
    public async Task<IActionResult> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var warehouse =
                await _inventoryService.GetWarehouseByIdAsync(
                    id, cancellationToken);

            return warehouse is null ? NotFound() : Ok(warehouse);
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
    [Authorize(Policy = "permission:inventory.warehouses.update")]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateWarehouseRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var warehouse =
                await _inventoryService.UpdateWarehouseAsync(
                    id, request, cancellationToken);

            return warehouse is null ? NotFound() : Ok(warehouse);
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
    [Authorize(Policy = "permission:inventory.warehouses.update")]
    public async Task<IActionResult> SetActiveStatus(
        Guid id,
        [FromBody] SetWarehouseStatusRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var warehouse =
                await _inventoryService.SetWarehouseActiveStatusAsync(
                    id, request.IsActive, cancellationToken);

            return warehouse is null ? NotFound() : Ok(warehouse);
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

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "permission:inventory.warehouses.delete")]
    public async Task<IActionResult> Delete(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var deleted = await _inventoryService.DeleteWarehouseAsync(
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

public sealed record SetWarehouseStatusRequest(bool IsActive);