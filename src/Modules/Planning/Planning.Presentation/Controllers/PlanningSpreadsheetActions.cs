using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Planning.Application.Contracts;

namespace Planning.Presentation.Controllers;

internal static class PlanningSpreadsheetActions
{
    private const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static IActionResult Download(ControllerBase controller, PlanningWorkbookDownload workbook) =>
        controller.File(workbook.Content, ContentType, workbook.FileName);

    public static async Task<IActionResult> ExportAsync(
        ControllerBase controller, Func<Task<PlanningWorkbookDownload?>> export)
    {
        try
        {
            var workbook = await export();
            return workbook is null ? controller.NotFound() : Download(controller, workbook);
        }
        catch (ArgumentException exception)
        {
            return controller.BadRequest(new { message = exception.Message });
        }
    }

    public static async Task<IActionResult> ImportAsync(
        ControllerBase controller, IFormFile? file, Func<Stream, Task<PlanningImportResult>> import)
    {
        if (file is null || file.Length == 0)
            return controller.BadRequest(new { message = "Please select an .xlsx file to import." });
        if (!string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
            return controller.BadRequest(new { message = "Only .xlsx files are supported." });

        try
        {
            await using var stream = file.OpenReadStream();
            var result = await import(stream);
            return result.Errors.Count == 0
                ? controller.Ok(result)
                : controller.UnprocessableEntity(new
                {
                    message = "The workbook contains validation errors. No changes were saved.",
                    errors = result.Errors
                });
        }
        catch (ArgumentException exception)
        {
            return controller.BadRequest(new { message = exception.Message });
        }
        catch (UnauthorizedAccessException exception)
        {
            return controller.StatusCode(StatusCodes.Status403Forbidden, new { message = exception.Message });
        }
        catch (PlanningWorkbookConflictException exception)
        {
            return controller.Conflict(new { message = exception.Message });
        }
    }
}
