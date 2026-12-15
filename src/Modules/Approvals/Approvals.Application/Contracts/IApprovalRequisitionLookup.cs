namespace Approvals.Application.Contracts;

/// <summary>
/// Minimal requisition information needed by the approval inbox. Implemented
/// in the API host using the Requisitions module's application service.
/// </summary>
public interface IApprovalRequisitionLookup
{
    Task<ApprovalRequisitionInfo?> GetAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default);
}

public sealed record ApprovalRequisitionInfo(
    Guid RequisitionId,
    string RequisitionNumber,
    Guid DepartmentId,
    Guid RequestedByEmployeeId,
    DateTime RequestedAtUtc,
    string Status,
    string? RequestedByEmployeeName = null);
