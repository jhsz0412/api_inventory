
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

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(typeof(EmployeeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCurrent(CancellationToken cancellationToken)
    {
        var employee = await employeeService.GetCurrentAsync(cancellationToken);
        return employee is null ? NotFound() : Ok(employee);
    }

    [Authorize]
    [HttpGet("me/profile-picture")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCurrentProfilePicture(
        CancellationToken cancellationToken)
    {
        var image = await employeeService.GetCurrentProfilePictureAsync(
            cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return image is null ? NotFound() : File(image.Content, image.ContentType);
    }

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

    [Authorize(Policy = "permission:employees.read")]
    [HttpGet("{id:guid}/profile-picture")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProfilePicture(
        Guid id,
        CancellationToken cancellationToken)
    {
        var image = await employeeService.GetVisibleProfilePictureAsync(
            id, cancellationToken);

        return image is null
            ? NotFound()
            : File(image.Content, image.ContentType);
    }

    [Authorize(Policy = "permission:employees.read")]
    [HttpGet("{id:guid}/signature-image")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSignatureImage(
        Guid id,
        CancellationToken cancellationToken)
    {
        var image = await employeeService.GetVisibleSignatureImageAsync(
            id, cancellationToken);

        return image is null
            ? NotFound()
            : File(image.Content, image.ContentType);
    }

    [Authorize(Policy = "permission:employees.manage")]
    [HttpPost]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Create(
        [FromForm] EmployeeFormRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var profilePicture = await ReadImageAsync(
                request.ProfilePicture,
                "Profile picture",
                cancellationToken);
            var signatureImage = await ReadImageAsync(
                request.SignatureImage,
                "Signature image",
                cancellationToken);

            var employee = await employeeService.CreateAsync(
                new CreateEmployeeRequest(
                    request.EmployeeNumber ?? string.Empty,
                    request.FirstName ?? string.Empty,
                    request.LastName ?? string.Empty,
                    request.DepartmentId,
                    request.PositionId,
                    request.MiddleName,
                    request.WorkEmail,
                    request.ContactNumber,
                    profilePicture,
                    signatureImage),
                cancellationToken);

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
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> Update(
        Guid id,
        [FromForm] EmployeeFormRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var profilePicture = await ReadImageAsync(
                request.ProfilePicture,
                "Profile picture",
                cancellationToken);
            var signatureImage = await ReadImageAsync(
                request.SignatureImage,
                "Signature image",
                cancellationToken);

            var employee = await employeeService.UpdateAsync(
                id,
                new UpdateEmployeeRequest(
                    request.FirstName ?? string.Empty,
                    request.LastName ?? string.Empty,
                    request.DepartmentId,
                    request.PositionId,
                    request.MiddleName,
                    request.WorkEmail,
                    request.ContactNumber,
                    request.RemoveProfilePicture,
                    request.RemoveSignatureImage,
                    profilePicture,
                    signatureImage),
                cancellationToken);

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

    private static async Task<EmployeeImageUpload?> ReadImageAsync(
        IFormFile? file,
        string label,
        CancellationToken cancellationToken)
    {
        if (file is null)
            return null;

        if (file.Length == 0)
            throw new ArgumentException($"{label} file is empty.");

        if (file.Length > EmployeeImageLimits.MaxBytes)
            throw new ArgumentException($"{label} must not exceed 2 MB.");

        using var memoryStream = new MemoryStream((int)file.Length);

        await file.CopyToAsync(memoryStream, cancellationToken);

        return new EmployeeImageUpload(
            memoryStream.ToArray(),
            file.ContentType ?? string.Empty,
            file.FileName ?? string.Empty);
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

    public sealed class EmployeeFormRequest
    {
        public string? EmployeeNumber { get; set; }

        public string? FirstName { get; set; }

        public string? LastName { get; set; }

        public Guid DepartmentId { get; set; }

        public Guid? PositionId { get; set; }

        public string? MiddleName { get; set; }

        public string? WorkEmail { get; set; }

        public string? ContactNumber { get; set; }

        public bool RemoveProfilePicture { get; set; }

        public bool RemoveSignatureImage { get; set; }

        public IFormFile? ProfilePicture { get; set; }

        public IFormFile? SignatureImage { get; set; }
    }
}
