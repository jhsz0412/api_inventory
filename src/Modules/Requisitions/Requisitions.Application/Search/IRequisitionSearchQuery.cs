namespace Requisitions.Application.Search;

public sealed record RequisitionSearchResult(
    Guid Id,
    string RequisitionNumber,
    string Purpose,
    string Status,
    Guid DepartmentId);

public sealed record RequisitionReference(
    Guid Id,
    string RequisitionNumber,
    string Status,
    Guid DepartmentId);

/// <summary>
/// Read-only search contract owned by the Requisitions module.
/// Department scope follows the existing rule: data.global.read allows
/// cross-department reads; otherwise only the caller's department is visible.
/// </summary>
public interface IRequisitionSearchQuery
{
    Task<IReadOnlyList<RequisitionSearchResult>> SearchAsync(
        string query,
        Guid? departmentId,
        bool hasGlobalAccess,
        int limit,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, RequisitionReference>> GetReferencesAsync(
        IReadOnlyCollection<Guid> requisitionIds,
        CancellationToken cancellationToken = default);
}
