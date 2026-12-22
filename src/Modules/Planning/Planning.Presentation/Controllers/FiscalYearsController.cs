using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Planning.Application.Contracts;
using Planning.Application.DTOs.FiscalYears;
using Planning.Application.Services.Spreadsheets;

namespace Planning.Presentation.Controllers;

[ApiController]
[Route("api/planning/fiscal-years")]
public sealed class FiscalYearsController(
    IFiscalYearService fiscalYearService) : ControllerBase
{
    [HttpGet("export")]
    [Authorize(Policy = "permission:planning.fiscal-years.read")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<IActionResult> Export(
        [FromServices] FiscalYearSpreadsheetService spreadsheet,
        [FromQuery] string? search,
        [FromQuery] string? status,
        CancellationToken cancellationToken) =>
        PlanningSpreadsheetActions.ExportAsync(this, async () =>
            await spreadsheet.ExportAsync(search, status, cancellationToken));

    [HttpGet("import-template")]
    [Authorize(Policy = "permission:planning.fiscal-years.read")]
    [Authorize(Policy = "permission:planning.fiscal-years.create")]
    [Authorize(Policy = "permission:planning.fiscal-years.update")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult DownloadImportTemplate([FromServices] FiscalYearSpreadsheetService spreadsheet) =>
        PlanningSpreadsheetActions.Download(this, spreadsheet.CreateTemplate());

    [HttpPost("import")]
    [Authorize(Policy = "permission:planning.fiscal-years.read")]
    [Authorize(Policy = "permission:planning.fiscal-years.create")]
    [Authorize(Policy = "permission:planning.fiscal-years.update")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(PlanningImportResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public Task<IActionResult> Import(
        [FromServices] FiscalYearSpreadsheetService spreadsheet,
        IFormFile? file,
        CancellationToken cancellationToken) =>
        PlanningSpreadsheetActions.ImportAsync(this, file, stream => spreadsheet.ImportAsync(stream, cancellationToken));

    [HttpGet]
    [Authorize(Policy = "permission:planning.fiscal-years.read")]
    public async Task<ActionResult<IReadOnlyList<FiscalYearResponse>>> GetAll(
        CancellationToken cancellationToken)
    {
        var fiscalYears = await fiscalYearService.GetAllAsync(
            cancellationToken);

        return Ok(fiscalYears);
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = "permission:planning.fiscal-years.read")]
    public async Task<ActionResult<FiscalYearResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var fiscalYear = await fiscalYearService.GetByIdAsync(
            id, cancellationToken);

        if (fiscalYear is null)
            return NotFound();

        return Ok(fiscalYear);
    }

    [HttpPost]
    [Authorize(Policy = "permission:planning.fiscal-years.create")]
    public async Task<ActionResult<FiscalYearResponse>> Create(
        CreateFiscalYearRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var fiscalYear = await fiscalYearService.CreateAsync(
                request, cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = fiscalYear.Id },
                fiscalYear);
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

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "permission:planning.fiscal-years.update")]
    public async Task<ActionResult<FiscalYearResponse>> Update(
        Guid id,
        UpdateFiscalYearRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var fiscalYear = await fiscalYearService.UpdateAsync(
                id, request, cancellationToken);

            if (fiscalYear is null)
                return NotFound();

            return Ok(fiscalYear);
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

    [HttpPatch("{id:guid}/activate")]
    [Authorize(Policy = "permission:planning.fiscal-years.update")]
    public async Task<IActionResult> Activate(
        Guid id,
        CancellationToken cancellationToken)
    {
        var activated = await fiscalYearService.ActivateAsync(
            id, cancellationToken);

        return activated ? NoContent() : NotFound();
    }

    [HttpPost("{id:guid}/open")]
    [Authorize(Policy = "permission:planning.fiscal-years.update")]
    public Task<IActionResult> Open(
        Guid id,
        CancellationToken cancellationToken)
    {
        return Activate(id, cancellationToken);
    }

    [HttpPatch("{id:guid}/deactivate")]
    [Authorize(Policy = "permission:planning.fiscal-years.update")]
    public async Task<IActionResult> Deactivate(
        Guid id,
        CancellationToken cancellationToken)
    {
        var deactivated = await fiscalYearService.DeactivateAsync(
            id, cancellationToken);

        return deactivated ? NoContent() : NotFound();
    }

    [HttpPost("{id:guid}/close")]
    [Authorize(Policy = "permission:planning.fiscal-years.update")]
    public Task<IActionResult> Close(
        Guid id,
        CancellationToken cancellationToken)
    {
        return Deactivate(id, cancellationToken);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "permission:planning.fiscal-years.delete")]
    public async Task<IActionResult> Delete(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var deleted = await fiscalYearService.DeleteAsync(
                id, cancellationToken);

            return deleted ? NoContent() : NotFound();
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new { message = exception.Message });
        }
    }
}
