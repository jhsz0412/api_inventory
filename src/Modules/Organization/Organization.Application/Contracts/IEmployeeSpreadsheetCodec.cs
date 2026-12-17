using Organization.Application.DTOs.Employees;

namespace Organization.Application.Contracts;

/// <summary>
/// Reads and writes the employee spreadsheet format. The concrete workbook
/// library is an infrastructure concern so the Application layer only works
/// with rows.
/// </summary>
public interface IEmployeeSpreadsheetCodec
{
    IReadOnlyList<EmployeeImportRow> Read(Stream stream);

    void Write(
        Stream stream,
        IReadOnlyCollection<EmployeeSpreadsheetRow> rows);
}
