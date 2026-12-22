namespace Planning.Application.Contracts;

public sealed record PlanningWorkbookSheet(
    string Name,
    IReadOnlyList<string> RequiredColumns,
    IReadOnlyList<string> DisplayColumns)
{
    public IEnumerable<string> Columns => RequiredColumns.Concat(DisplayColumns);
}

public sealed record PlanningWorkbookRow(
    int Number,
    IReadOnlyDictionary<string, string> Values);

public interface IPlanningWorkbook
{
    IReadOnlyDictionary<string, IReadOnlyList<PlanningWorkbookRow>> Read(
        Stream stream, params PlanningWorkbookSheet[] sheets);

    byte[] Write(params (PlanningWorkbookSheet Sheet, IEnumerable<object?[]> Rows)[] sheets);
}

public sealed record PlanningImportError(string Sheet, int RowNumber, string Column, string Message);

public sealed record PlanningImportResult(
    int TotalRows,
    int Created,
    int Updated,
    int Unchanged,
    IReadOnlyList<PlanningImportError> Errors);

public sealed record PlanningWorkbookDownload(byte[] Content, string FileName);

public interface IPlanningWorkbookTransaction
{
    Task<PlanningImportResult> ImportAsync(
        Func<Task<PlanningImportResult>> import,
        CancellationToken cancellationToken);
}

public sealed class PlanningWorkbookConflictException(Exception innerException)
    : Exception("Planning records changed during import. No changes were saved. Refresh and try again.", innerException);
