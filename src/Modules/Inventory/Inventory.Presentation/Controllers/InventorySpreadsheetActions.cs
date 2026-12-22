using Inventory.Application.DTOs;
using Inventory.Application.Interfaces;
using Inventory.Application.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Inventory.Presentation.Controllers;

internal static class InventorySpreadsheetActions
{
    private const string ContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static async Task<IActionResult> ExportAsync(
        ControllerBase controller,
        InventorySpreadsheetService service,
        InventoryWorksheet sheet,
        InventorySpreadsheetFilters filters,
        CancellationToken token)
    {
        try
        {
            var workbook = await service.ExportAsync(sheet, filters, token);
            return controller.File(workbook.Content, ContentType, workbook.FileName);
        }
        catch (UnauthorizedAccessException exception)
        {
            return controller.StatusCode(StatusCodes.Status403Forbidden, new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return controller.BadRequest(new { message = exception.Message });
        }
    }

    public static IActionResult Template(
        ControllerBase controller, InventorySpreadsheetService service, InventoryWorksheet sheet)
    {
        var workbook = service.CreateTemplate(sheet);
        return controller.File(workbook.Content, ContentType, workbook.FileName);
    }

    public static async Task<IActionResult> ImportAsync(
        ControllerBase controller,
        InventorySpreadsheetService service,
        InventoryWorksheet sheet,
        IFormFile? file,
        CancellationToken token)
    {
        if (file is null || file.Length == 0)
            return controller.BadRequest(new { message = "Please select an .xlsx file to import." });

        if (!string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
            return controller.BadRequest(new { message = "Only .xlsx files are supported." });

        try
        {
            await using var stream = file.OpenReadStream();
            var result = await service.ImportAsync(sheet, stream, token);
            return result.Errors.Count == 0
                ? controller.Ok(result)
                : controller.UnprocessableEntity(new
                {
                    message = "The import file contains validation errors. No changes were saved.",
                    errors = result.Errors
                });
        }
        catch (UnauthorizedAccessException exception)
        {
            return controller.StatusCode(StatusCodes.Status403Forbidden, new { message = exception.Message });
        }
        catch (InventorySpreadsheetConflictException exception)
        {
            return controller.Conflict(new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return controller.BadRequest(new { message = exception.Message });
        }
    }
}
