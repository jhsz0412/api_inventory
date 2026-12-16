namespace Approvals.Application.Contracts;

/// <summary>
/// Minimal PPMP information needed by the approval inbox. Implemented in the
/// API host using the Planning module's application service, so Approvals
/// never reads the Planning DbContext.
/// </summary>
public interface IApprovalPpmpLookup
{
    Task<ApprovalPpmpInfo?> GetAsync(
        Guid ppmpId,
        CancellationToken cancellationToken = default);
}

public sealed record ApprovalPpmpInfo(
    Guid PpmpId,
    string Code,
    Guid DepartmentId,
    Guid? CreatedByEmployeeId,
    DateTime? SubmittedAtUtc,
    string Status);
