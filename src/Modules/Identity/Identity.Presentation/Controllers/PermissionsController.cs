using Identity.Application.DTOs.Permissions;
using Identity.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using BuildingBlocks.Application.Spreadsheets;
using Identity.Application.Services;

namespace Identity.Presentation.Controllers;

[ApiController]
[Route("api/identity/permissions")]
public sealed class PermissionsController(
    IPermissionService permissionService) : ControllerBase
{
    [HttpGet("export")]
    [Authorize(Policy = "permission:identity.permissions.manage")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> Export(
        [FromServices] IdentitySpreadsheetService spreadsheet,
        [FromQuery] string? search,
        CancellationToken cancellationToken) =>
        SpreadsheetActions.ExportAsync(this, () =>
            spreadsheet.ExportAsync(IdentityWorkbook.Permissions, search, null, cancellationToken));

    [HttpGet("import-template")]
    [Authorize(Policy = "permission:identity.permissions.manage")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult DownloadImportTemplate([FromServices] IdentitySpreadsheetService spreadsheet) =>
        SpreadsheetActions.Download(this, spreadsheet.CreateTemplate(IdentityWorkbook.Permissions));

    [HttpPost("import")]
    [Authorize(Policy = "permission:identity.permissions.manage")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(SettingsImportResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Import(
        [FromServices] IdentitySpreadsheetService spreadsheet,
        IFormFile? file,
        CancellationToken cancellationToken) =>
        SpreadsheetActions.ImportAsync(this, file, stream => spreadsheet.ImportAsync(IdentityWorkbook.Permissions, stream, cancellationToken));

    [Authorize(Policy = "permission:identity.permissions.manage")]
    [HttpPost]
    [ProducesResponseType(
        typeof(PermissionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PermissionResponse>> Create(
        [FromBody] CreatePermissionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var permission = await permissionService.CreateAsync(
                request, cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = permission.Id },
                permission);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [Authorize(Policy = "permission:identity.permissions.manage")]
    [HttpGet]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<PermissionResponse>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyCollection<PermissionResponse>>> GetAll(
        CancellationToken cancellationToken)
    {
        var permissions = await permissionService.GetAllAsync(
            cancellationToken);

        return Ok(permissions);
    }

    [Authorize(Policy = "permission:identity.permissions.manage")]
    [HttpGet("{id:guid}")]
    [ProducesResponseType(
        typeof(PermissionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PermissionResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var permission = await permissionService.GetByIdAsync(
            id, cancellationToken);

        return permission is null ? NotFound() : Ok(permission);
    }

    [Authorize(Policy = "permission:identity.permissions.manage")]
    [HttpPut("{id:guid}")]
    [ProducesResponseType(
        typeof(PermissionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PermissionResponse>> Update(
        Guid id,
        [FromBody] UpdatePermissionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var permission = await permissionService.UpdateAsync(
                id, request, cancellationToken);

            return permission is null ? NotFound() : Ok(permission);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [Authorize(Policy = "permission:identity.permissions.manage")]
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var deleted = await permissionService.DeleteAsync(
                id, cancellationToken);

            return deleted ? NoContent() : NotFound();
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }
}
