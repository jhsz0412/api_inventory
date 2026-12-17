using Organization.Application.DTOs.Employees;

namespace Organization.Application.Services.Employees;

public interface IEmployeeImportExportService
{
    /// <summary>
    /// Exports the employees visible to the current caller, optionally
    /// narrowed by the same search, status, and department filters used by
    /// the employee table. Callers with <c>data.global.read</c> receive every
    /// employee; other callers receive only employees in their own department.
    /// </summary>
    Task<byte[]> ExportAsync(
        EmployeeExportFilter? filter = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns an empty workbook that uses the same columns as the export so
    /// the file can be filled in and imported again.
    /// </summary>
    Task<byte[]> CreateTemplateAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates the whole sheet first. If every row is valid, creates and
    /// updates employees by employee number in one save. If any row is
    /// invalid, no employees are changed and the row errors are returned.
    /// </summary>
    Task<EmployeeImportResult> ImportAsync(
        Stream fileStream,
        CancellationToken cancellationToken = default);
}
