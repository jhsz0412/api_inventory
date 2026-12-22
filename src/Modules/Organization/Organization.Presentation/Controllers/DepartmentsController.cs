using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs.Directory;
using Organization.Application.Services.Directory;
using Organization.Domain.Entities;
using Organization.Application.DTOs.Departments;
using Organization.Application.Services.Departments;
using Microsoft.AspNetCore.Authorization;

namespace Organization.Presentation.Controllers;

[ApiController]
[Route("api/departments")]
[Authorize(Policy = "permission:departments.read")]
public sealed class DepartmentsController(
    IDepartmentService departmentService) : ControllerBase
{
    [HttpGet("export")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> Export(
        [FromServices] DirectorySpreadsheetService<Department> spreadsheet,
        [FromQuery] string? search,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        DirectorySpreadsheetActions.ExportAsync(this, spreadsheet, search, status, cancellationToken);

    [HttpGet("import-template")]
    [Authorize(Policy = "permission:departments.create")]
    [Authorize(Policy = "permission:departments.update")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult DownloadImportTemplate(
        [FromServices] DirectorySpreadsheetService<Department> spreadsheet) =>
        DirectorySpreadsheetActions.Template(this, spreadsheet);

    [HttpPost("import")]
    [Authorize(Policy = "permission:departments.create")]
    [Authorize(Policy = "permission:departments.update")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(DirectoryImportResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Import(
        [FromServices] DirectorySpreadsheetService<Department> spreadsheet,
        IFormFile? file,
        CancellationToken cancellationToken) =>
        DirectorySpreadsheetActions.ImportAsync(this, spreadsheet, file, cancellationToken);

    [HttpGet]
    public async Task<IActionResult> GetAll(
        CancellationToken cancellationToken)
    {
        var departments = await departmentService.GetAllAsync(
            cancellationToken);

        return Ok(departments);
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "permission:departments.read")]
    public async Task<IActionResult> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var department = await departmentService.GetByIdAsync(
            id, cancellationToken);

        return department is null
            ? NotFound()
            : Ok(department);
    }

    [HttpPost]
    [Authorize(Policy = "permission:departments.create")]
    public async Task<IActionResult> Create(
        [FromBody] CreateDepartmentRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var department = await departmentService.CreateAsync(
                request, cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = department.Id },
                department);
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
    [Authorize(Policy = "permission:departments.update")]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateDepartmentRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var department = await departmentService.UpdateAsync(
                id, request, cancellationToken);

            return department is null
                ? NotFound()
                : Ok(department);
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

    [HttpPatch("{id:guid}/status")]
    [Authorize(Policy = "permission:departments.update")]
    public async Task<IActionResult> UpdateStatus(
        Guid id,
        [FromBody] UpdateDepartmentStatusRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var updated = await departmentService.SetStatusAsync(
                id, request.IsActive, cancellationToken);

            return updated ? NoContent() : NotFound();
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }

    [HttpGet("processing")]
    [Authorize(Policy = "permission:departments.read")]
    public async Task<IActionResult> GetProcessingDepartment(
        CancellationToken cancellationToken)
    {
        var department = await departmentService.GetProcessingDepartmentAsync(
            cancellationToken);

        return department is null ? NotFound() : Ok(department);
    }

    /// <summary>
    /// Designates or removes the single centralized processing department.
    /// The dedicated permission is seeded only to the System Administrator
    /// role, so only System Administrators can configure it by default.
    /// </summary>
    [HttpPut("{id:guid}/processing")]
    [Authorize(Policy = "permission:departments.processing.manage")]
    public async Task<IActionResult> SetProcessingDepartment(
        Guid id,
        [FromBody] SetProcessingDepartmentRequest request,
        CancellationToken cancellationToken)
    {
        // The processing department is a system-level configuration. Only the
        // System Administrator role may change it, in addition to the
        // dedicated permission policy.
        if (!User.IsInRole("System Administrator"))
        {
            return StatusCode(
                StatusCodes.Status403Forbidden,
                new
                {
                    message = "Only the System Administrator can configure the " +
                        "centralized processing department."
                });
        }

        try
        {
            var department = await departmentService.SetProcessingDepartmentAsync(
                id, request.IsProcessingDepartment, cancellationToken);

            return department is null ? NotFound() : Ok(department);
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

    public sealed record UpdateDepartmentStatusRequest(bool IsActive);

    public sealed record SetProcessingDepartmentRequest(bool IsProcessingDepartment);
}
