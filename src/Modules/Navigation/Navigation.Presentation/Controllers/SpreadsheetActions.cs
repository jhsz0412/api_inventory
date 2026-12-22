using BuildingBlocks.Application.Spreadsheets;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Navigation.Presentation.Controllers;

internal static class SpreadsheetActions
{
    private const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static IActionResult Download(ControllerBase controller, SettingsWorkbookDownload download) =>
        controller.File(download.Content, ContentType, download.FileName);

    public static async Task<IActionResult> ExportAsync(
        ControllerBase controller, Func<Task<SettingsWorkbookDownload>> export)
    {
        try
        {
            return Download(controller, await export());
        }
        catch (ArgumentException exception)
        {
            return controller.BadRequest(new { message = exception.Message });
        }
    }

    public static async Task<IActionResult> ImportAsync(
        ControllerBase controller, IFormFile? file, Func<Stream, Task<SettingsImportResult>> import)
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
        catch (SettingsWorkbookConflictException exception)
        {
            return controller.Conflict(new { message = exception.Message });
        }
    }
}
