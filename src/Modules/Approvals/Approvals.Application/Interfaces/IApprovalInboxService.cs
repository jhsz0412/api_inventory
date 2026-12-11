using Approvals.Application.DTOs.Approvals;

namespace Approvals.Application.Interfaces;

public interface IApprovalInboxService
{
    Task<PendingApprovalPageResponse> GetPendingForEmployeeAsync(
        Guid employeeId,
        int page,
        int pageSize,
        Guid? departmentId = null,
        CancellationToken cancellationToken = default);
}
