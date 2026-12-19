using Approvals.Application.Contracts;
using Approvals.Application.DTOs.Workflows;
using Approvals.Application.Interfaces;
using Approvals.Application.Security;
using Approvals.Domain.Entities;
using Approvals.Domain.Enums;
using Approvals.Domain.Exceptions;
using BuildingBlocks.Application.Security;

namespace Approvals.Application.Services;

public sealed class ApprovalWorkflowService : IApprovalWorkflowService
{
    private const string ManagePermission = "approvals.workflows.manage";
    private readonly IApprovalsRepository _repository;
    private readonly IApprovalOrganizationDirectory _organizationDirectory;
    private readonly IAccessContextProvider _accessContextProvider;

    public ApprovalWorkflowService(
        IApprovalsRepository repository,
        IApprovalOrganizationDirectory organizationDirectory,
        IAccessContextProvider accessContextProvider)
    {
        _repository = repository;
        _organizationDirectory = organizationDirectory;
        _accessContextProvider = accessContextProvider;
    }

    public async Task<IReadOnlyList<ApprovalWorkflowDepartmentOption>> GetDepartmentOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);
        if (access is null)
            return [];

        var organizationScope = await ApprovalVisibility.HasOrganizationWorkflowScopeAsync(
            access, _organizationDirectory, cancellationToken);
        var departments = await _organizationDirectory.GetDepartmentsAsync(cancellationToken);
        return departments
            .Where(department => organizationScope || ApprovalVisibility.CanReadDepartment(access, department.DepartmentId))
            .OrderBy(department => department.Name)
            .Select(department => new ApprovalWorkflowDepartmentOption(department.DepartmentId,
                department.Name, department.Code, department.IsActive,
                access.HasPermission(ManagePermission) &&
                (organizationScope || ApprovalVisibility.CanManageDepartment(access, department.DepartmentId))))
            .ToArray();
    }

    public async Task<IReadOnlyList<ApprovalWorkflowApproverOption>> GetApproverOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);
        if (access is null || !access.HasPermission(ManagePermission) ||
            (access.DepartmentId is null && !access.IsSystemAdministrator))
            return [];

        var organizationScope = access.HasGlobalAccess ||
            await ApprovalVisibility.HasOrganizationWorkflowScopeAsync(access, _organizationDirectory, cancellationToken);
        var employees = await _organizationDirectory.GetActiveApproversAsync(
            organizationScope ? null : access.DepartmentId, cancellationToken);
        return employees.OrderBy(employee => employee.LastName).ThenBy(employee => employee.FirstName)
            .Select(employee => new ApprovalWorkflowApproverOption(
                employee.EmployeeId, employee.DisplayName, employee.EmployeeNumber))
            .ToArray();
    }

    /// <summary>
    /// Creates a workflow and activates it in the same unit of work.
    ///
    /// Activating the new workflow deactivates the previous active workflow of
    /// the same department and approval type. Workflows of other approval types
    /// keep their state, so a requisition workflow and a PPMP workflow can be
    /// active at the same time.
    /// </summary>
    public async Task<ApprovalWorkflowResponse> CreateAsync(
        CreateApprovalWorkflowRequest request,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureActor(actorEmployeeId);
        EnsureApprovalType(request.ApprovalType);
        ValidateSteps(request.Steps);

        await EnsureDepartmentAccessAsync(
            request.DepartmentId, cancellationToken);

        await EnsureDepartmentUsableAsync(
            request.DepartmentId, cancellationToken);

        await EnsureApproversEligibleAsync(
            request.Steps, cancellationToken);

        var departmentWorkflows = await _repository.GetWorkflowsByDepartmentAsync(
            request.DepartmentId, cancellationToken);

        // Names are unique per department and approval type, so the same name
        // may exist once for requisitions and once for PPMPs.
        if (departmentWorkflows.Any(x =>
            x.ApprovalType == request.ApprovalType &&
            string.Equals(
                x.Name, request.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(
                "A workflow with this name already exists for the department " +
                "and approval type.");
        }

        var workflow = new DepartmentApprovalWorkflow(
            request.DepartmentId, request.Name, request.ApprovalType);

        foreach (var step in request.Steps.OrderBy(x => x.SequenceOrder))
            workflow.AddStep(step.ApproverEmployeeId, step.SequenceOrder);

        var previousActive = departmentWorkflows
            .Where(x =>
                x.Id != workflow.Id &&
                x.ApprovalType == request.ApprovalType &&
                x.IsActive)
            .ToList();

        await using var transaction =
            await _repository.BeginTransactionAsync(cancellationToken);

        if (previousActive.Count > 0)
        {
            foreach (var previous in previousActive)
            {
                previous.Deactivate();

                _repository.AddAuditLog(new ApprovalAuditLog(
                    actorEmployeeId,
                    ApprovalAuditAction.WorkflowDeactivated,
                    departmentId: previous.DepartmentId,
                    departmentApprovalWorkflowId: previous.Id,
                    previousStatus: "Active",
                    newStatus: "Inactive",
                    comments: previous.Name,
                    approvalType: previous.ApprovalType));
            }

            // Flush the deactivations first: the filtered unique index allows
            // only one active row per department and type, so it must be free
            // before the new active row is inserted.
            await _repository.SaveChangesAsync(cancellationToken);
        }

        workflow.Activate();

        _repository.AddWorkflow(workflow);

        _repository.AddAuditLog(new ApprovalAuditLog(
            actorEmployeeId,
            ApprovalAuditAction.WorkflowCreated,
            departmentId: request.DepartmentId,
            departmentApprovalWorkflowId: workflow.Id,
            previousStatus: "Inactive",
            newStatus: "Active",
            comments: workflow.Name,
            approvalType: workflow.ApprovalType));

        await _repository.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return await MapAsync(workflow, cancellationToken);
    }

    public async Task<ApprovalWorkflowResponse?> GetByIdAsync(
        Guid workflowId,
        CancellationToken cancellationToken = default)
    {
        var workflow = await _repository.GetWorkflowByIdAsync(
            workflowId, cancellationToken);

        if (workflow is null)
            return null;

        var access = await _accessContextProvider.GetAsync(cancellationToken);

        // Workflow steps name the assigned approvers of a department, so the
        // configuration is department-owned data.
        return await ApprovalVisibility.CanReadWorkflowDepartmentAsync(
                access, workflow.DepartmentId, _organizationDirectory, cancellationToken)
            ? await MapAsync(workflow, cancellationToken)
            : null;
    }

    public async Task<IReadOnlyCollection<ApprovalWorkflowResponse>>
        GetByDepartmentAsync(
            Guid departmentId,
            ApprovalType? approvalType = null,
            CancellationToken cancellationToken = default)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);

        if (!await ApprovalVisibility.CanReadWorkflowDepartmentAsync(
                access, departmentId, _organizationDirectory, cancellationToken))
            return [];

        var workflows = await _repository.GetWorkflowsByDepartmentAsync(
            departmentId, cancellationToken);

        if (approvalType.HasValue)
        {
            workflows = workflows
                .Where(x => x.ApprovalType == approvalType.Value)
                .ToList();
        }

        return await MapAsync(workflows, cancellationToken);
    }

    /// <summary>
    /// Trusted cross-module read used to check whether a department has an
    /// active workflow before a record changes state. It does not apply the
    /// caller's departmental visibility, because the caller is a trusted
    /// internal integration, not a caller-facing read. Never expose it over
    /// HTTP.
    /// </summary>
    public async Task<IReadOnlyCollection<ApprovalWorkflowResponse>>
        GetByDepartmentForIntegrationAsync(
            Guid departmentId,
            ApprovalType approvalType = ApprovalType.Requisition,
            CancellationToken cancellationToken = default)
    {
        var workflows = await _repository.GetWorkflowsByDepartmentAsync(
            departmentId, cancellationToken);

        var scoped = workflows
            .Where(x => x.ApprovalType == approvalType)
            .ToList();

        return await MapAsync(scoped, cancellationToken);
    }

    public async Task<ApprovalWorkflowResponse> UpdateAsync(
        Guid workflowId,
        UpdateApprovalWorkflowRequest request,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureActor(actorEmployeeId);
        ValidateSteps(request.Steps);

        var workflow = await _repository.GetWorkflowByIdAsync(
            workflowId, cancellationToken)
            ?? throw new KeyNotFoundException("Approval workflow not found.");

        await EnsureDepartmentAccessAsync(
            workflow.DepartmentId, cancellationToken);

        if (workflow.IsActive)
            throw new InvalidOperationException(
                "Deactivate the workflow before changing its approvers.");

        await EnsureApproversEligibleAsync(
            request.Steps, cancellationToken);

        var departmentWorkflows = await _repository.GetWorkflowsByDepartmentAsync(
            workflow.DepartmentId, cancellationToken);

        if (departmentWorkflows.Any(x => x.Id != workflowId &&
            x.ApprovalType == workflow.ApprovalType &&
            string.Equals(x.Name, request.Name.Trim(),
                StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(
                "A workflow with this name already exists for the department " +
                "and approval type.");
        }

        var replacement = new DepartmentApprovalWorkflow(
            workflow.DepartmentId, request.Name, workflow.ApprovalType);

        foreach (var step in request.Steps.OrderBy(x => x.SequenceOrder))
            replacement.AddStep(step.ApproverEmployeeId, step.SequenceOrder);

        workflow.ReplaceConfiguration(replacement.Name, replacement.Steps);

        // Replacement steps are new rows that belong to an already-tracked
        // workflow, so they must be staged as inserts explicitly.
        _repository.AddWorkflowSteps(workflow.Steps);

        _repository.AddAuditLog(new ApprovalAuditLog(
            actorEmployeeId,
            ApprovalAuditAction.WorkflowUpdated,
            departmentId: workflow.DepartmentId,
            departmentApprovalWorkflowId: workflow.Id,
            previousStatus: "Inactive",
            newStatus: "Inactive",
            comments: workflow.Name,
            approvalType: workflow.ApprovalType));

        await _repository.SaveChangesAsync(cancellationToken);

        return await MapAsync(workflow, cancellationToken);
    }

    public async Task<ApprovalWorkflowResponse> SetStatusAsync(
        Guid workflowId,
        SetApprovalWorkflowStatusRequest request,
        Guid actorEmployeeId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureActor(actorEmployeeId);

        var workflow = await _repository.GetWorkflowByIdAsync(
            workflowId, cancellationToken)
            ?? throw new KeyNotFoundException("Approval workflow not found.");

        await EnsureDepartmentAccessAsync(
            workflow.DepartmentId, cancellationToken);

        // Nothing to do when the requested state is already in effect.
        if (workflow.IsActive == request.IsActive)
            return await MapAsync(workflow, cancellationToken);

        if (!request.IsActive)
        {
            workflow.Deactivate();

            _repository.AddAuditLog(new ApprovalAuditLog(
                actorEmployeeId,
                ApprovalAuditAction.WorkflowDeactivated,
                departmentId: workflow.DepartmentId,
                departmentApprovalWorkflowId: workflow.Id,
                previousStatus: "Active",
                newStatus: "Inactive",
                comments: workflow.Name,
                approvalType: workflow.ApprovalType));

            await _repository.SaveChangesAsync(cancellationToken);

            return await MapAsync(workflow, cancellationToken);
        }

        await EnsureStoredApproversEligibleAsync(
            workflow, cancellationToken);

        var departmentWorkflows = await _repository.GetWorkflowsByDepartmentAsync(
            workflow.DepartmentId, cancellationToken);

        // Only a workflow of the same approval type competes for activation.
        var otherActive = departmentWorkflows
            .Where(x =>
                x.Id != workflow.Id &&
                x.ApprovalType == workflow.ApprovalType &&
                x.IsActive)
            .ToList();

        await using var transaction =
            await _repository.BeginTransactionAsync(cancellationToken);

        if (otherActive.Count > 0)
        {
            // Deactivate the previous workflow of this type first. This keeps
            // the filtered unique index satisfied while the new workflow is
            // activated in the following save.
            foreach (var other in otherActive)
            {
                other.Deactivate();

                _repository.AddAuditLog(new ApprovalAuditLog(
                    actorEmployeeId,
                    ApprovalAuditAction.WorkflowDeactivated,
                    departmentId: other.DepartmentId,
                    departmentApprovalWorkflowId: other.Id,
                    previousStatus: "Active",
                    newStatus: "Inactive",
                    comments: other.Name,
                    approvalType: other.ApprovalType));
            }

            await _repository.SaveChangesAsync(cancellationToken);
        }

        workflow.Activate();

        _repository.AddAuditLog(new ApprovalAuditLog(
            actorEmployeeId,
            ApprovalAuditAction.WorkflowActivated,
            departmentId: workflow.DepartmentId,
            departmentApprovalWorkflowId: workflow.Id,
            previousStatus: "Inactive",
            newStatus: "Active",
            comments: workflow.Name,
            approvalType: workflow.ApprovalType));

        await _repository.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return await MapAsync(workflow, cancellationToken);
    }

    /// <summary>
    /// Resolves management scope after the controller checks the functional permission.
    /// </summary>
    private async Task EnsureDepartmentAccessAsync(
        Guid departmentId,
        CancellationToken cancellationToken)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);

        if (ApprovalVisibility.CanManageDepartment(access, departmentId))
            return;

        if (access?.HasPermission(ManagePermission) == true &&
            await ApprovalVisibility.HasOrganizationWorkflowScopeAsync(
                access, _organizationDirectory, cancellationToken))
            return;

        throw new ApprovalAuthorizationException(
            "You are not authorized to manage approval workflows for this department.");
    }

    private async Task EnsureDepartmentUsableAsync(
        Guid departmentId,
        CancellationToken cancellationToken)
    {
        if (departmentId == Guid.Empty)
            throw new ArgumentException("Department ID is required.");

        var department = await _organizationDirectory.GetDepartmentAsync(
            departmentId, cancellationToken);

        if (department is null)
            throw new ArgumentException(
                "The selected department was not found.");

        if (!department.IsActive)
            throw new InvalidOperationException(
                "The selected department is inactive.");
    }

    private async Task EnsureApproversEligibleAsync(
        IReadOnlyCollection<ApprovalWorkflowStepRequest> steps,
        CancellationToken cancellationToken)
    {
        foreach (var step in steps)
        {
            var employee = await _organizationDirectory.GetEmployeeAsync(
                step.ApproverEmployeeId, cancellationToken);

            if (employee is null)
                throw new ArgumentException(
                    $"Approver employee '{step.ApproverEmployeeId}' was not found.");

            if (!employee.IsActive)
                throw new InvalidOperationException(
                    $"Approver employee '{step.ApproverEmployeeId}' is inactive " +
                    "and cannot approve.");
        }
    }

    /// <summary>
    /// Revalidates the stored approvers before a workflow becomes active.
    /// Employee eligibility can change after the workflow was configured.
    /// </summary>
    private async Task EnsureStoredApproversEligibleAsync(
        DepartmentApprovalWorkflow workflow,
        CancellationToken cancellationToken)
    {
        foreach (var step in workflow.Steps)
        {
            var employee = await _organizationDirectory.GetEmployeeAsync(
                step.ApproverEmployeeId, cancellationToken);

            if (employee is null)
                throw new InvalidOperationException(
                    $"Approver employee '{step.ApproverEmployeeId}' no longer exists.");

            if (!employee.IsActive)
                throw new InvalidOperationException(
                    $"Approver employee '{step.ApproverEmployeeId}' is inactive " +
                    "and cannot approve.");
        }
    }

    private static void EnsureApprovalType(ApprovalType approvalType)
    {
        if (!Enum.IsDefined(approvalType))
            throw new ArgumentException(
                "Unknown approval type.", nameof(approvalType));
    }

    private static void ValidateSteps(
        IReadOnlyCollection<ApprovalWorkflowStepRequest>? steps)
    {
        if (steps is null || steps.Count == 0)
            throw new ArgumentException(
                "At least one approver is required.", nameof(steps));

        if (steps.Any(x => x.ApproverEmployeeId == Guid.Empty))
            throw new ArgumentException("Approver employee IDs are required.");

        if (steps.Select(x => x.ApproverEmployeeId).Distinct().Count()
            != steps.Count)
            throw new ArgumentException(
                "An employee cannot appear more than once in a workflow.");

        var ordered = steps.OrderBy(x => x.SequenceOrder).ToList();

        for (var i = 0; i < ordered.Count; i++)
            if (ordered[i].SequenceOrder != i + 1)
                throw new ArgumentException(
                    "Sequence orders must be consecutive, starting at 1.");
    }

    private static void EnsureActor(Guid actorEmployeeId)
    {
        if (actorEmployeeId == Guid.Empty)
            throw new ArgumentException("Actor employee ID is required.");
    }

    /// <summary>
    /// Resolves the assigned approver names in one batch so a workflow
    /// response never exposes a raw employee id. Names are optional data: a
    /// removed employee renders as an empty cell instead of failing the read.
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, string>> ResolveApproverNamesAsync(
        IEnumerable<DepartmentApprovalWorkflow> workflows,
        CancellationToken cancellationToken)
    {
        var approverIds = workflows
            .SelectMany(workflow =>
                workflow.Steps.Select(step => step.ApproverEmployeeId))
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToArray();

        if (approverIds.Length == 0)
            return new Dictionary<Guid, string>();

        var employees = await _organizationDirectory.GetEmployeesAsync(
            approverIds, cancellationToken);

        return employees.ToDictionary(
            entry => entry.Key,
            entry => entry.Value.DisplayName);
    }

    private async Task<ApprovalWorkflowResponse> MapAsync(
        DepartmentApprovalWorkflow workflow,
        CancellationToken cancellationToken)
    {
        var approverNames = await ResolveApproverNamesAsync(
            [workflow], cancellationToken);

        return Map(workflow, approverNames);
    }

    private async Task<IReadOnlyCollection<ApprovalWorkflowResponse>> MapAsync(
        IReadOnlyCollection<DepartmentApprovalWorkflow> workflows,
        CancellationToken cancellationToken)
    {
        var approverNames = await ResolveApproverNamesAsync(
            workflows, cancellationToken);

        return workflows
            .Select(workflow => Map(workflow, approverNames))
            .ToList();
    }

    private static ApprovalWorkflowResponse Map(
        DepartmentApprovalWorkflow workflow,
        IReadOnlyDictionary<Guid, string> approverNames)
    {
        return new ApprovalWorkflowResponse
        {
            Id = workflow.Id,
            DepartmentId = workflow.DepartmentId,
            ApprovalType = workflow.ApprovalType,
            Name = workflow.Name,
            IsActive = workflow.IsActive,
            CreatedAtUtc = workflow.CreatedAtUtc,
            UpdatedAtUtc = workflow.UpdatedAtUtc,
            Steps = workflow.Steps
                .OrderBy(x => x.SequenceOrder)
                .Select(x => new ApprovalWorkflowStepResponse
                {
                    Id = x.Id,
                    ApproverEmployeeId = x.ApproverEmployeeId,
                    ApproverEmployeeName =
                        approverNames.GetValueOrDefault(x.ApproverEmployeeId),
                    SequenceOrder = x.SequenceOrder
                }).ToList()
        };
    }
}
