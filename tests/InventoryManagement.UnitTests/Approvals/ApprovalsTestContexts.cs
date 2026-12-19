using Approvals.Application.Contracts;
using Approvals.Application.DTOs.Approvals;
using Approvals.Application.Interfaces;
using Approvals.Domain.Entities;
using Approvals.Domain.Enums;
using Approvals.Infrastructure.Persistence;
using BuildingBlocks.Application.Security;
using Microsoft.EntityFrameworkCore;

namespace InventoryManagement.UnitTests.Approvals;

internal static class ApprovalsTestContexts
{
    public static ApprovalsDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApprovalsDbContext>()
            .UseInMemoryDatabase($"approvals-{Guid.NewGuid():N}")
            .Options;

        return new ApprovalsDbContext(options);
    }
}

internal sealed class FakeApprovalsAccessContextProvider(
    AccessContext? accessContext) : IAccessContextProvider
{
    public Task<AccessContext?> GetAsync(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(accessContext);
    }
}

internal static class ApprovalsTestAccess
{
    public static AccessContext Create(
        Guid employeeId,
        Guid? departmentId,
        params string[] permissions)
    {
        return new AccessContext(
            Guid.NewGuid(),
            employeeId,
            departmentId,
            permissions);
    }
}

internal sealed class FakeOrganizationDirectory : IApprovalOrganizationDirectory
{
    public Dictionary<Guid, ApprovalEmployeeInfo> Employees { get; } = [];

    public Dictionary<Guid, ApprovalDepartmentInfo> Departments { get; } = [];

    public FakeOrganizationDirectory AddDepartment(
        Guid id,
        string name = "Administration",
        bool isActive = true,
        bool isProcessingDepartment = false)
    {
        Departments[id] = new ApprovalDepartmentInfo(id, name, isActive, isProcessingDepartment);
        return this;
    }

    public FakeOrganizationDirectory AddEmployee(
        Guid id,
        bool isActive = true,
        string firstName = "Test",
        string? middleName = null,
        string lastName = "Approver",
        string employeeNumber = "EMP-0001")
    {
        Employees[id] = new ApprovalEmployeeInfo(
            id,
            employeeNumber,
            firstName,
            middleName,
            lastName,
            isActive);

        return this;
    }

    public Task<ApprovalEmployeeInfo?> GetEmployeeAsync(
        Guid employeeId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(
            Employees.TryGetValue(employeeId, out var employee)
                ? employee
                : null);
    }

    public Task<IReadOnlyDictionary<Guid, ApprovalEmployeeInfo>>
        GetEmployeesAsync(
            IReadOnlyCollection<Guid> employeeIds,
            CancellationToken cancellationToken = default)
    {
        IReadOnlyDictionary<Guid, ApprovalEmployeeInfo> found = employeeIds
            .Where(Employees.ContainsKey)
            .Distinct()
            .ToDictionary(id => id, id => Employees[id]);

        return Task.FromResult(found);
    }

    public Task<ApprovalDepartmentInfo?> GetDepartmentAsync(
        Guid departmentId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(
            Departments.TryGetValue(departmentId, out var department)
                ? department
                : null);
    }

    public Task<IReadOnlyList<ApprovalDepartmentInfo>> GetDepartmentsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ApprovalDepartmentInfo>>(Departments.Values.ToArray());

    public Task<IReadOnlyList<ApprovalEmployeeInfo>> GetActiveApproversAsync(
        Guid? departmentId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ApprovalEmployeeInfo>>(Employees.Values.Where(employee => employee.IsActive).ToArray());
}

/// <summary>
/// Delegates to a real repository but lets a test replace SaveChanges. This is
/// used to simulate a database concurrency conflict.
/// </summary>
internal sealed class DelegatingApprovalsRepository(
    IApprovalsRepository inner) : IApprovalsRepository
{
    public Func<CancellationToken, Task>? SaveOverride { get; init; }

    public Task<DepartmentApprovalWorkflow?> GetWorkflowByIdAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default) =>
        inner.GetWorkflowByIdAsync(workflowId, cancellationToken);

    public Task<IReadOnlyCollection<DepartmentApprovalWorkflow>>
        GetWorkflowsByDepartmentAsync(
            Guid departmentId,
            CancellationToken cancellationToken = default) =>
        inner.GetWorkflowsByDepartmentAsync(departmentId, cancellationToken);

    public Task<DepartmentApprovalWorkflow?> GetActiveWorkflowByDepartmentAsync(
        Guid departmentId,
        ApprovalType approvalType,
        CancellationToken cancellationToken = default) =>
        inner.GetActiveWorkflowByDepartmentAsync(
            departmentId, approvalType, cancellationToken);

    public Task<RequisitionApproval?> GetApprovalByRequisitionIdAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default) =>
        inner.GetApprovalByRequisitionIdAsync(requisitionId, cancellationToken);

    public Task<IReadOnlyCollection<RequisitionApproval>>
        GetApprovalsByRequisitionIdsAsync(
            IReadOnlyCollection<Guid> requisitionIds,
            CancellationToken cancellationToken = default) =>
        inner.GetApprovalsByRequisitionIdsAsync(
            requisitionIds, cancellationToken);

    public Task<PpmpApproval?> GetPpmpApprovalByPpmpIdAsync(
        Guid ppmpId,
        CancellationToken cancellationToken = default) =>
        inner.GetPpmpApprovalByPpmpIdAsync(ppmpId, cancellationToken);

    public Task<IReadOnlyCollection<ApprovalAuditLog>>
        GetAuditLogsByRequisitionIdAsync(
            Guid requisitionId,
            CancellationToken cancellationToken = default) =>
        inner.GetAuditLogsByRequisitionIdAsync(
            requisitionId, cancellationToken);

    public Task<IReadOnlyCollection<ApprovalAuditLog>>
        GetAuditLogsByWorkflowIdAsync(
            Guid workflowId,
            CancellationToken cancellationToken = default) =>
        inner.GetAuditLogsByWorkflowIdAsync(workflowId, cancellationToken);

    public Task<PendingApprovalItemPage> GetPendingApprovalItemsByApproverAsync(
        Guid approverEmployeeId,
        Guid? departmentId,
        int skip,
        int take,
        CancellationToken cancellationToken = default) =>
        inner.GetPendingApprovalItemsByApproverAsync(
            approverEmployeeId, departmentId, skip, take, cancellationToken);

    public void AddWorkflow(DepartmentApprovalWorkflow workflow) =>
        inner.AddWorkflow(workflow);

    public void AddWorkflowSteps(
        IEnumerable<DepartmentApprovalWorkflowStep> steps) =>
        inner.AddWorkflowSteps(steps);

    public void AddApproval(RequisitionApproval approval) =>
        inner.AddApproval(approval);

    public void AddPpmpApproval(PpmpApproval approval) =>
        inner.AddPpmpApproval(approval);

    public void AddAuditLog(ApprovalAuditLog auditLog) =>
        inner.AddAuditLog(auditLog);

    public Task<IApprovalsTransaction> BeginTransactionAsync(
        CancellationToken cancellationToken = default) =>
        inner.BeginTransactionAsync(cancellationToken);

    public Task SaveChangesAsync(
        CancellationToken cancellationToken = default) =>
        SaveOverride is null
            ? inner.SaveChangesAsync(cancellationToken)
            : SaveOverride(cancellationToken);
}

internal sealed class FakeRequisitionLookup : IApprovalRequisitionLookup
{
    public Dictionary<Guid, ApprovalRequisitionInfo> Requisitions { get; } = [];

    public FakeRequisitionLookup Add(
        Guid id,
        string number,
        Guid departmentId,
        Guid requestedByEmployeeId,
        DateTime requestedAtUtc,
        string status = "Submitted")
    {
        Requisitions[id] = new ApprovalRequisitionInfo(
            id,
            number,
            departmentId,
            requestedByEmployeeId,
            requestedAtUtc,
            status);

        return this;
    }

    public Task<ApprovalRequisitionInfo?> GetAsync(
        Guid requisitionId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(
            Requisitions.TryGetValue(requisitionId, out var requisition)
                ? requisition
                : null);
    }
}

internal sealed class FakePpmpLookup : IApprovalPpmpLookup
{
    public Dictionary<Guid, ApprovalPpmpInfo> Ppmps { get; } = [];

    public FakePpmpLookup Add(
        Guid id,
        string code,
        Guid departmentId,
        Guid? createdByEmployeeId,
        DateTime? submittedAtUtc,
        string status = "Submitted")
    {
        Ppmps[id] = new ApprovalPpmpInfo(
            id,
            code,
            departmentId,
            createdByEmployeeId,
            submittedAtUtc,
            status);

        return this;
    }

    public Task<ApprovalPpmpInfo?> GetAsync(
        Guid ppmpId,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(
            Ppmps.TryGetValue(ppmpId, out var ppmp)
                ? ppmp
                : null);
    }
}
