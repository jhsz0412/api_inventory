using Approvals.Application.Contracts;
using Approvals.Domain.Entities;
using BuildingBlocks.Application.Security;

namespace Approvals.Application.Security;

/// <summary>
/// Department and assigned-approver visibility rules for approval data.
/// </summary>
/// <remarks>
/// A missing <see cref="AccessContext"/> always denies access. A missing
/// <see cref="AccessContext.DepartmentId"/> only denies department-scoped
/// access; it never widens it. Workflow configuration also recognizes the
/// designated Processing Department and the System Administrator role.
/// <para>
/// An employee assigned to any step of a specific approval may read that
/// approval, so a legitimate cross-department approval task stays visible.
/// This rule is scoped to the approval the employee is assigned to; it does
/// not grant access to other approvals, and it never grants approval authority.
/// </para>
/// </remarks>
internal static class ApprovalVisibility
{
    /// <summary>
    /// True when the caller may read the approval process and its audit
    /// history: global read, the requisition's department, or a step
    /// assignment on this approval.
    /// </summary>
    public static bool CanReadApproval(
        AccessContext? access,
        RequisitionApproval approval)
    {
        ArgumentNullException.ThrowIfNull(approval);

        return CanReadApproval(
            access,
            approval.DepartmentId,
            approval.Steps.Select(step => step.ApproverEmployeeId));
    }

    /// <summary>
    /// Same rule as <see cref="CanReadApproval(AccessContext?, RequisitionApproval)"/>,
    /// applied to a PPMP approval snapshot.
    /// </summary>
    public static bool CanReadApproval(
        AccessContext? access,
        PpmpApproval approval)
    {
        ArgumentNullException.ThrowIfNull(approval);

        return CanReadApproval(
            access,
            approval.DepartmentId,
            approval.Steps.Select(step => step.ApproverEmployeeId));
    }

    private static bool CanReadApproval(
        AccessContext? access,
        Guid departmentId,
        IEnumerable<Guid> approverEmployeeIds)
    {
        if (access is null)
            return false;

        if (access.HasGlobalAccess)
            return true;

        if (access.DepartmentId is Guid ownDepartmentId &&
            ownDepartmentId == departmentId)
        {
            return true;
        }

        return approverEmployeeIds.Any(
            employeeId => employeeId == access.EmployeeId);
    }

    /// <summary>
    /// True when the caller may read department-owned configuration, such as
    /// an approval workflow. Global read widens visibility only; it does not
    /// grant any functional permission.
    /// </summary>
    public static bool CanReadDepartment(
        AccessContext? access,
        Guid departmentId)
    {
        if (access is null)
            return false;

        if (access.HasGlobalAccess)
            return true;

        return access.DepartmentId is Guid ownDepartmentId &&
            ownDepartmentId == departmentId;
    }

    public static async Task<bool> CanReadWorkflowDepartmentAsync(
        AccessContext? access, Guid departmentId, IApprovalOrganizationDirectory organization, CancellationToken token) =>
        CanReadDepartment(access, departmentId) ||
        await HasOrganizationWorkflowScopeAsync(access, organization, token);

    public static async Task<bool> HasOrganizationWorkflowScopeAsync(
        AccessContext? access, IApprovalOrganizationDirectory organization, CancellationToken token)
    {
        if (access?.IsSystemAdministrator == true)
            return true;

        return access?.DepartmentId is Guid departmentId &&
            await organization.GetDepartmentAsync(departmentId, token) is
                { IsActive: true, IsProcessingDepartment: true };
    }

    /// <summary>
    /// True when the caller may change department-owned configuration, such as
    /// an approval workflow.
    /// </summary>
    /// <remarks>
    /// Write authorization is deliberately narrower than read visibility.
    /// <see cref="AccessContext.HasGlobalAccess"/> is not consulted here,
    /// because cross-department read visibility is not a management scope and
    /// must never authorize a write. Organization-wide workflow managers
    /// are checked separately by the workflow service.
    /// </remarks>
    public static bool CanManageDepartment(
        AccessContext? access,
        Guid departmentId)
    {
        if (access is null)
            return false;

        return access.DepartmentId is Guid ownDepartmentId &&
            ownDepartmentId == departmentId;
    }
}
