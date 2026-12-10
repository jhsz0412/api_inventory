namespace Planning.Application.Contracts;

public sealed record PlanningDepartmentInfo(
    Guid Id,
    string Code,
    string Name,
    bool IsActive);

/// <summary>
/// Planning-side contract for validating department ownership without
/// referencing the Organization module directly.
/// </summary>
public interface IPlanningDepartmentLookup
{
    Task<PlanningDepartmentInfo?> GetByIdAsync(
        Guid departmentId,
        CancellationToken cancellationToken = default);
}
