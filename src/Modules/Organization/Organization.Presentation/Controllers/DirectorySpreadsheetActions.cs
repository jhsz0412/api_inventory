using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Organization.Application.Contracts;
using Organization.Application.Services.Directory;
using Organization.Domain.Entities;

namespace Organization.Presentation.Controllers;

internal static class DirectorySpreadsheetActions
{
    private const string SpreadsheetContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static async Task<IActionResult> ExportAsync<T>(
        ControllerBase controller,
        DirectorySpreadsheetService<T> service,
        string? search,
        string? status,
        CancellationToken cancellationToken)
        where T : class, IOrganizationDirectoryEntry
    {
        try
        {
            var content = await service.ExportAsync(search, status, cancellationToken);
            return controller.File(
                content,
                SpreadsheetContentType,
                OrganizationExportFileName.Create(service.SheetName.ToLowerInvariant(), status));
        }
        catch (ArgumentException exception)
        {
            return controller.BadRequest(new { message = exception.Message });
        }
    }

    public static IActionResult Template<T>(
        ControllerBase controller,
        DirectorySpreadsheetService<T> service)
        where T : class, IOrganizationDirectoryEntry =>
        controller.File(service.CreateTemplate(), SpreadsheetContentType,
            $"{service.SheetName.ToLowerInvariant()}-import-template.xlsx");

    public static async Task<IActionResult> ImportAsync<T>(
        ControllerBase controller,
        DirectorySpreadsheetService<T> service,
        IFormFile? file,
        CancellationToken cancellationToken)
        where T : class, IOrganizationDirectoryEntry
    {
        if (file is null || file.Length == 0)
        {
            return controller.BadRequest(new { message = "Please select an .xlsx file to import." });
        }

        if (!string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            return controller.BadRequest(new { message = "Only .xlsx files are supported." });
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var result = await service.ImportAsync(stream, cancellationToken);
            if (result.Errors.Count > 0)
            {
                return controller.UnprocessableEntity(new
                {
                    message = "The import file contains validation errors. No changes were saved.",
                    errors = result.Errors
                });
            }

            return controller.Ok(result);
        }
        catch (DirectoryImportConflictException exception)
        {
            return controller.Conflict(new { message = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return controller.BadRequest(new { message = exception.Message });
        }
    }
}
