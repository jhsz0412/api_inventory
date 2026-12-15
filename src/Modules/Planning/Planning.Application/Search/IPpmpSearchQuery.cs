namespace Planning.Application.Search;

public sealed record PpmpSearchResult(
    Guid Id,
    string Code,
    string? Description,
    string Status);

/// <summary>
/// Read-only PPMP search. Department scope follows the existing PPMP rule:
/// data.global.read allows cross-department reads; otherwise only the caller's
/// department is visible.
/// </summary>
public interface IPpmpSearchQuery
{
    Task<IReadOnlyList<PpmpSearchResult>> SearchAsync(
        string query,
        Guid? departmentId,
        bool hasGlobalAccess,
        int limit,
        CancellationToken cancellationToken = default);
}
