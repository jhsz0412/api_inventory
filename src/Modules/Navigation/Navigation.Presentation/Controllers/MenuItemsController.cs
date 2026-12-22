
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using BuildingBlocks.Application.Spreadsheets;
using Navigation.Application.DTOs;
using Navigation.Application.Interfaces;
using Navigation.Application.Services;
using System.Runtime.InteropServices;

namespace Navigation.Presentation.Controllers;

[ApiController]
[Route("api/menu-items")]
[Authorize]
public sealed class MenuItemsController(
    IMenuItemService menuItemService,
    IGroupMenuVisibilityService groupMenuVisibilityService,
    IGroupMenuAssignmentService groupMenuAssignmentService) : ControllerBase
{
    [HttpGet("export")]
    [Authorize(Policy = "permission:navigation.menus.read")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> Export(
        [FromServices] MenuSpreadsheetService spreadsheet,
        [FromQuery] string? search,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        SpreadsheetActions.ExportAsync(this, () =>
            spreadsheet.ExportAsync(search, status, cancellationToken));

    [HttpGet("import-template")]
    [Authorize(Policy = "permission:navigation.menus.read")]
    [Authorize(Policy = "permission:navigation.menus.create")]
    [Authorize(Policy = "permission:navigation.menus.update")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult DownloadImportTemplate([FromServices] MenuSpreadsheetService spreadsheet) =>
        SpreadsheetActions.Download(this, spreadsheet.CreateTemplate());

    [HttpPost("import")]
    [Authorize(Policy = "permission:navigation.menus.read")]
    [Authorize(Policy = "permission:navigation.menus.create")]
    [Authorize(Policy = "permission:navigation.menus.update")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(SettingsImportResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Import(
        [FromServices] MenuSpreadsheetService spreadsheet,
        IFormFile? file,
        CancellationToken cancellationToken) =>
        SpreadsheetActions.ImportAsync(this, file, stream => spreadsheet.ImportAsync(stream, cancellationToken));

    [HttpGet]
    [Authorize(Policy = "permission:navigation.menus.read")]
    public async Task<ActionResult<IReadOnlyList<MenuItemResponse>>> GetAll(
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(
            User.FindFirst("employeeId")?.Value,
            out var employeeId))
        {
            return Unauthorized();
        }

        var menuItems = await groupMenuVisibilityService.GetVisibleMenuItemsAsync(
            employeeId,
            cancellationToken);

        return Ok(menuItems);
    }

    [HttpGet("catalog")]
    [Authorize(Policy = "permission:navigation.menus.read")]
    public async Task<ActionResult<IReadOnlyList<MenuItemResponse>>> GetCatalog(
        CancellationToken cancellationToken)
    {
        var menuItems = await menuItemService.GetAllAsync(
            cancellationToken);

        return Ok(menuItems);
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "permission:navigation.menus.read")]
    public async Task<ActionResult<MenuItemResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var menuItem = await menuItemService.GetByIdAsync(
            id,
            cancellationToken);

        if (menuItem is null)
        {
            return NotFound();
        }

        return Ok(menuItem);
    }


    [HttpPost]
    [Authorize(Policy = "permission:navigation.menus.create")]
    public async Task<ActionResult<MenuItemResponse>> Create(
        CreateMenuItemRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            // Validate the group before creating the menu.
            await groupMenuAssignmentService.ValidateActiveGroupAsync(
                request.GroupId,
                cancellationToken);

            // Create the menu record.
            var menuItem = await menuItemService.CreateAsync(
                request,
                cancellationToken);

            // Automatically assign the new menu to the selected group.
            await groupMenuAssignmentService.AssignMenuAsync(
                request.GroupId,
                menuItem.Id,
                cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = menuItem.Id },
                menuItem);
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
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
    [Authorize(Policy = "permission:navigation.menus.update")]
    public async Task<ActionResult<MenuItemResponse>> Update(
        Guid id,
        UpdateMenuItemRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var menuItem = await menuItemService.UpdateAsync(
                id,
                request,
                cancellationToken);

            if (menuItem is null)
            {
                return NotFound();
            }

            return Ok(menuItem);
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

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "permission:navigation.menus.delete")]
    public async Task<IActionResult> Deactivate(
        Guid id,
        CancellationToken cancellationToken)
    {
        var deactivated = await menuItemService.DeactivateAsync(
            id,
            cancellationToken);

        if (!deactivated)
        {
            return NotFound();
        }

        return NoContent();
    }


    [HttpGet("groups/{groupId:guid}")]
    [Authorize(Policy = "permission:navigation.menus.read")]
    public async Task<ActionResult<IReadOnlyList<MenuItemResponse>>> GetAssignedMenus(
        Guid groupId,
        CancellationToken cancellationToken)
    {
        try
        {
            var menuItems = await groupMenuAssignmentService.GetAssignedMenuItemsAsync(
                groupId,
                cancellationToken);

            return Ok(menuItems);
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

    [HttpPost("groups/{groupId:guid}/{menuItemId:guid}")]
    [Authorize(Policy = "permission:navigation.menus.update")]
    public async Task<IActionResult> AssignMenuToGroup(
        Guid groupId,
        Guid menuItemId,
        CancellationToken cancellationToken)
    {
        try
        {
            await groupMenuAssignmentService.AssignMenuAsync(
                groupId,
                menuItemId,
                cancellationToken);

            return NoContent();
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new { message = exception.Message });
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

    [HttpDelete("groups/{groupId:guid}/{menuItemId:guid}")]
    [Authorize(Policy = "permission:navigation.menus.update")]
    public async Task<IActionResult> RemoveMenuFromGroup(
        Guid groupId,
        Guid menuItemId,
        CancellationToken cancellationToken)
    {
        try
        {
            var removed = await groupMenuAssignmentService.RemoveMenuAsync(
                groupId,
                menuItemId,
                cancellationToken);

            if (!removed)
            {
                return NotFound(new
                {
                    message = "The menu assignment was not found."
                });
            }

            return NoContent();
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


}
