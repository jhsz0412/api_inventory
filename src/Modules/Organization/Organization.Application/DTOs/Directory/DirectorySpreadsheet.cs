namespace Organization.Application.DTOs.Directory;

public sealed record DirectorySpreadsheetRow(
    int RowNumber,
    string? Code,
    string? Name,
    string? Status);

public sealed record DirectoryImportError(
    int RowNumber,
    string Column,
    string Message);

public sealed record DirectoryImportResult(
    int TotalRows,
    int Created,
    int Updated,
    int Unchanged,
    IReadOnlyList<DirectoryImportError> Errors);
