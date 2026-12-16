namespace Planning.Application.Contracts;

/// <summary>
/// Narrow read-access lookup used by the PPMP read path. An employee assigned
/// to any step of a PPMP approval may read that specific PPMP even when it
/// belongs to another department, so a cross-department approval task stays
/// reachable. It never grants access to other PPMPs and never grants approval
/// authority. Implemented in the API host by the Approvals adapter.
/// </summary>
public interface IPpmpApprovalAccessProvider
{
    Task<bool> IsAssignedApproverAsync(
        Guid ppmpId,
        Guid employeeId,
        CancellationToken cancellationToken = default);
}
