namespace Approvals.Application.DTOs.Workflows;

public sealed record ApprovalWorkflowDepartmentOption(
    Guid Id, string Name, string? Code, bool IsActive, bool CanManage);

public sealed record ApprovalWorkflowApproverOption(Guid Id, string Name, string EmployeeNumber);
