using Approvals.Application.Contracts;
using Approvals.Application.DTOs.Approvals;
using Approvals.Application.Interfaces;
using Approvals.Domain.Enums;

namespace Approvals.Application.Services;

public sealed class ApprovalInboxService : IApprovalInboxService
{
    private const int MaxPageSize = 100;

    private readonly IApprovalsRepository _repository;
    private readonly IApprovalRequisitionLookup _requisitionLookup;
    private readonly IApprovalOrganizationDirectory _organizationDirectory;

    public ApprovalInboxService(
        IApprovalsRepository repository,
        IApprovalRequisitionLookup requisitionLookup,
        IApprovalOrganizationDirectory organizationDirectory)
    {
        _repository = repository;
        _requisitionLookup = requisitionLookup;
        _organizationDirectory = organizationDirectory;
    }

    public async Task<PendingApprovalPageResponse> GetPendingForEmployeeAsync(
        Guid employeeId,
        int page,
        int pageSize,
        Guid? departmentId = null,
        CancellationToken cancellationToken = default)
    {
        if (employeeId == Guid.Empty)
            throw new ArgumentException("Employee ID is required.");

        if (page < 1)
            throw new ArgumentOutOfRangeException(
                nameof(page), "Page must be at least 1.");

        if (pageSize is < 1 or > MaxPageSize)
            throw new ArgumentOutOfRangeException(
                nameof(pageSize),
                $"Page size must be between 1 and {MaxPageSize}.");

        if (departmentId == Guid.Empty)
            departmentId = null;

        var skip = (page - 1) * pageSize;

        var result = await _repository.GetPendingApprovalStepsByApproverAsync(
            employeeId,
            departmentId,
            skip,
            pageSize,
            cancellationToken);

        var departmentNames = new Dictionary<Guid, string?>();

        var items = new List<PendingApprovalResponse>(result.Items.Count);

        foreach (var step in result.Items)
        {
            var requisition = await _requisitionLookup.GetAsync(
                step.RequisitionId, cancellationToken);

            if (!departmentNames.TryGetValue(step.DepartmentId, out var name))
            {
                var department = await _organizationDirectory.GetDepartmentAsync(
                    step.DepartmentId, cancellationToken);

                name = department?.Name;
                departmentNames[step.DepartmentId] = name;
            }

            items.Add(new PendingApprovalResponse
            {
                ApprovalId = step.ApprovalId,
                StepId = step.StepId,
                RequisitionId = step.RequisitionId,
                RequisitionNumber = requisition?.RequisitionNumber ?? string.Empty,
                DepartmentId = step.DepartmentId,
                DepartmentName = name,
                RequestedByEmployeeId =
                    requisition?.RequestedByEmployeeId ?? Guid.Empty,
                RequestedByEmployeeName = requisition?.RequestedByEmployeeName,
                RequisitionRequestedAtUtc =
                    requisition?.RequestedAtUtc ?? step.StartedAtUtc,
                ApprovalStartedAtUtc = step.StartedAtUtc,
                CurrentSequenceOrder = step.SequenceOrder,
                TotalSteps = step.TotalSteps,
                ApprovalStatus = step.IsCompleted
                    ? "Completed"
                    : step.IsRejected
                        ? "Rejected"
                        : "PendingApproval",
                RequisitionStatus = requisition?.Status ?? "Unknown",
                StepStatus = ApprovalStepStatus.Pending
            });
        }

        return new PendingApprovalPageResponse
        {
            Page = page,
            PageSize = pageSize,
            TotalCount = result.TotalCount,
            Items = items
        };
    }
}
