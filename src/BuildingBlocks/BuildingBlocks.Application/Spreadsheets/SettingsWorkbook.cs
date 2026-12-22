namespace BuildingBlocks.Application.Spreadsheets;

public sealed record SettingsWorkbookSheet(string Name, string Resource, IReadOnlyList<string> Columns)
{
    public string TemplateFileName => $"{Resource}-import-template.xlsx";

    public string ExportFileName(string filter) =>
        FormattableString.Invariant($"{Resource}-{filter}-{DateTime.UtcNow:MM-dd-yyyy}.xlsx");
}

public sealed record SettingsWorkbookDownload(byte[] Content, string FileName);

public sealed record SettingsImportError(int RowNumber, string Column, string Message);

public sealed record SettingsImportResult(
    int TotalRows, int Created, int Updated, int Unchanged, IReadOnlyList<SettingsImportError> Errors)
{
    public static SettingsImportResult Rejected(int totalRows, IReadOnlyList<SettingsImportError> errors) =>
        new(totalRows, 0, 0, 0, errors);
}

public interface ISettingsWorkbook
{
    IReadOnlyList<SettingsWorkbookRow> Read(Stream stream, SettingsWorkbookSheet sheet);

    byte[] Write(SettingsWorkbookSheet sheet, IEnumerable<object?[]> rows);
}

public interface ISettingsImportTransaction<TService>
{
    Task<SettingsImportResult> ImportAsync(
        Func<Task<SettingsImportResult>> import, CancellationToken cancellationToken);
}

public sealed class SettingsWorkbookConflictException(Exception innerException)
    : Exception("The import conflicts with existing data or a concurrent change. No changes were saved.", innerException);
