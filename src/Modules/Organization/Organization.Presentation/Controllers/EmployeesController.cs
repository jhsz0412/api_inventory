
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.DTOs.Employees;
using Organization.Application.Services.Employees;

namespace Organization.Presentation.Controllers;

[ApiController]
[Route("api/employees")]
public sealed class EmployeesController(
    IEmployeeService employeeService,
    IEmployeeImportExportService employeeImportExportService) : ControllerBase
{
    private const string SpreadsheetContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    [Authorize(Policy = "permission:employees.read")]
    [HttpGet]
    public async Task<IActionResult> GetAll(
        CancellationToken cancellationToken)
    {
        var employees = await employeeService.GetVisibleAsync(
            cancellationToken);

        return Ok(employees);
    }

    [Authorize(Policy = "permission:employees.read")]
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var employee = await employeeService.GetVisibleByIdAsync(
            id, cancellationToken);

        return employee is null ? NotFound() : Ok(employee);
    }

    [Authorize(Policy = "permission:employees.manage")]
    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateEmployeeRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var employee = await employeeService.CreateAsync(
                request, cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = employee.Id },
                employee);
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

    [Authorize(Policy = "permission:employees.manage")]
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateEmployeeRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var employee = await employeeService.UpdateAsync(
                id, request, cancellationToken);

            return employee is null ? NotFound() : Ok(employee);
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

    [Authorize(Policy = "permission:employees.manage")]
    [HttpPatch("{id:guid}/status")]
    public async Task<IActionResult> UpdateStatus(
        Guid id,
        [FromBody] UpdateEmployeeStatusRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await employeeService.SetStatusAsync(
            id, request.IsActive, cancellationToken);

        return updated ? NoContent() : NotFound();
    }

    [Authorize(Policy = "permission:employees.read")]
    [HttpGet("export")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Export(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] Guid? departmentId,
        CancellationToken cancellationToken)
    {
        try
        {
            var fileContent = await employeeImportExportService.ExportAsync(
                new EmployeeExportFilter(search, status, departmentId),
                cancellationToken);

            return File(
                fileContent,
                SpreadsheetContentType,
                $"employees-{DateTime.UtcNow:yyyyMMdd}.xlsx");
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { message = exception.Message });
        }
    }

    [Authorize(Policy = "permission:employees.manage")]
    [HttpGet("import-template")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> DownloadImportTemplate(
        CancellationToken cancellationToken)
    {
        var fileContent = await employeeImportExportService
            .CreateTemplateAsync(cancellationToken);

        return File(
            fileContent,
            SpreadsheetContentType,
            "employee-import-template.xlsx");
    }

    [Authorize(Policy = "permission:employees.manage")]
    [HttpPost("import")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(
        typeof(EmployeeImportResult),
        StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Import(
        [FromForm] IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new
            {
                message = "Please select an .xlsx file to import."
            });
        }

        if (!string.Equals(
                Path.GetExtension(file.FileName),
                ".xlsx",
                StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new
            {
                message = "Only .xlsx files are supported."
            });
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var result = await employeeImportExportService.ImportAsync(
                stream,
                cancellationToken);

            if (result.Errors.Count > 0)
            {
                return UnprocessableEntity(new
                {
                    message = "The import file contains validation errors. " +
                        "No employees were imported.",
                    errors = result.Errors
                });
            }

            return Ok(result);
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

    public sealed record UpdateEmployeeStatusRequest(bool IsActive);
}
