using Identity.Application.DTOs.Roles;
using Identity.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using BuildingBlocks.Application.Spreadsheets;
using Identity.Application.Services;

namespace Identity.Presentation.Controllers;

[ApiController]
[Route("api/identity/roles")]
public sealed class RolesController(
    IRoleService roleService) : ControllerBase
{
    [HttpGet("export")]
    [Authorize(Policy = "permission:identity.roles.manage")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> Export(
        [FromServices] IdentitySpreadsheetService spreadsheet,
        [FromQuery] string? search,
        CancellationToken cancellationToken) =>
        SpreadsheetActions.ExportAsync(this, () =>
            spreadsheet.ExportAsync(IdentityWorkbook.Roles, search, null, cancellationToken));

    [HttpGet("import-template")]
    [Authorize(Policy = "permission:identity.roles.manage")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult DownloadImportTemplate([FromServices] IdentitySpreadsheetService spreadsheet) =>
        SpreadsheetActions.Download(this, spreadsheet.CreateTemplate(IdentityWorkbook.Roles));

    [HttpPost("import")]
    [Authorize(Policy = "permission:identity.roles.manage")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(SettingsImportResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Import(
        [FromServices] IdentitySpreadsheetService spreadsheet,
        IFormFile? file,
        CancellationToken cancellationToken) =>
        SpreadsheetActions.ImportAsync(this, file, stream => spreadsheet.ImportAsync(IdentityWorkbook.Roles, stream, cancellationToken));

    [Authorize(Policy = "permission:identity.roles.manage")]
    [HttpPost]
    [ProducesResponseType(typeof(RoleResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoleResponse>> Create(
        [FromBody] CreateRoleRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var role = await roleService.CreateAsync(
                request, cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = role.Id },
                role);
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

    [Authorize(Policy = "permission:identity.roles.manage")]
    [HttpGet]
    [ProducesResponseType(
        typeof(IReadOnlyCollection<RoleResponse>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyCollection<RoleResponse>>> GetAll(
        CancellationToken cancellationToken)
    {
        var roles = await roleService.GetAllAsync(cancellationToken);
        return Ok(roles);
    }

    [Authorize(Policy = "permission:identity.roles.manage")]
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(RoleResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RoleResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var role = await roleService.GetByIdAsync(id, cancellationToken);

        return role is null ? NotFound() : Ok(role);
    }

    [Authorize(Policy = "permission:identity.roles.manage")]
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(RoleResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoleResponse>> Update(
        Guid id,
        [FromBody] UpdateRoleRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var role = await roleService.UpdateAsync(
                id, request, cancellationToken);

            return role is null ? NotFound() : Ok(role);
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

    [Authorize(Policy = "permission:identity.roles.manage")]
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
            var deleted = await roleService.DeleteAsync(
                id, cancellationToken);

            return deleted ? NoContent() : NotFound();
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }
}
