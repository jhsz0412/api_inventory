using Planning.Application.DTOs.Ppmps;

namespace Planning.Application.Contracts;

/// <summary>
/// Coordinates the PPMP lifecycle with the Approvals module.
///
/// Planning must not reference Approvals, so this contract lives here and the
/// implementation is an adapter in the API host. Every PPMP transition that
/// depends on an approval decision goes through it, which keeps the PPMP status
/// and the approval process moving together.
/// </summary>
public interface IPpmpApprovalCoordinator
{
    /// <summary>
    /// Submits a draft or returned PPMP and starts its approval process.
    /// Returns <see langword="null"/> when the PPMP does not exist or is not in
    /// the caller's own department.
    /// </summary>
    Task<PpmpResponse?> SubmitAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        string? comments = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Records the caller's decision on the current approval step. The PPMP is
    /// approved only when the final step approves.
    /// </summary>
    Task<PpmpResponse?> ApproveAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        string? comments = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a rejection on the current approval step and rejects the PPMP.
    /// </summary>
    Task<PpmpResponse?> RejectAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        string? comments = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the PPMP for revision and closes any open approval process.
    /// </summary>
    Task<PpmpResponse?> ReturnForRevisionAsync(
        Guid ppmpId,
        Guid actorEmployeeId,
        string? comments = null,
        CancellationToken cancellationToken = default);
}
