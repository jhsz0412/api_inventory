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
    private readonly IApprovalPpmpLookup _ppmpLookup;
    private readonly IApprovalOrganizationDirectory _organizationDirectory;

    public ApprovalInboxService(
        IApprovalsRepository repository,
        IApprovalRequisitionLookup requisitionLookup,
        IApprovalPpmpLookup ppmpLookup,
        IApprovalOrganizationDirectory organizationDirectory)
    {
        _repository = repository;
        _requisitionLookup = requisitionLookup;
        _ppmpLookup = ppmpLookup;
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

        var result = await _repository.GetPendingApprovalItemsByApproverAsync(
            employeeId,
            departmentId,
            skip,
            pageSize,
            cancellationToken);

        var ppmpById = await LoadPpmpsAsync(result.Items, cancellationToken);
        var creatorNames = await LoadCreatorNamesAsync(
            ppmpById, cancellationToken);

        var departmentNames = new Dictionary<Guid, string?>();

        var items = new List<PendingApprovalResponse>(result.Items.Count);

        foreach (var step in result.Items)
        {
            if (!departmentNames.TryGetValue(step.DepartmentId, out var name))
            {
                var department = await _organizationDirectory.GetDepartmentAsync(
                    step.DepartmentId, cancellationToken);

                name = department?.Name;
                departmentNames[step.DepartmentId] = name;
            }

            var requisition = step.ApprovalType == ApprovalType.Requisition
                ? await _requisitionLookup.GetAsync(
                    step.SubjectId, cancellationToken)
                : null;

            var ppmp = step.ApprovalType == ApprovalType.Ppmp
                ? ppmpById.GetValueOrDefault(step.SubjectId)
                : null;

            var requestedByEmployeeId =
                requisition?.RequestedByEmployeeId ??
                ppmp?.CreatedByEmployeeId ??
                Guid.Empty;

            items.Add(new PendingApprovalResponse
            {
                ApprovalType = step.ApprovalType,
                ApprovalId = step.ApprovalId,
                StepId = step.StepId,
                SubjectId = step.SubjectId,
                SubjectNumber =
                    requisition?.RequisitionNumber ?? ppmp?.Code ?? string.Empty,
                DepartmentId = step.DepartmentId,
                DepartmentName = name,
                RequestedByEmployeeId = requestedByEmployeeId,
                RequestedByEmployeeName =
                    requisition?.RequestedByEmployeeName ??
                    creatorNames.GetValueOrDefault(requestedByEmployeeId),
                RequestedAtUtc =
                    requisition?.RequestedAtUtc ??
                    ppmp?.SubmittedAtUtc ??
                    step.StartedAtUtc,
                ApprovalStartedAtUtc = step.StartedAtUtc,
                CurrentSequenceOrder = step.SequenceOrder,
                TotalSteps = step.TotalSteps,
                ApprovalStatus = step.IsCancelled
                    ? "Cancelled"
                    : step.IsCompleted
                        ? "Completed"
                        : step.IsRejected
                            ? "Rejected"
                            : "PendingApproval",
                SubjectStatus =
                    requisition?.Status ?? ppmp?.Status ?? "Unknown",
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

    private async Task<IReadOnlyDictionary<Guid, ApprovalPpmpInfo?>>
        LoadPpmpsAsync(
            IReadOnlyCollection<PendingApprovalItemData> items,
            CancellationToken cancellationToken)
    {
        var ppmpById = new Dictionary<Guid, ApprovalPpmpInfo?>();

        foreach (var ppmpId in items
            .Where(item => item.ApprovalType == ApprovalType.Ppmp)
            .Select(item => item.SubjectId)
            .Distinct())
        {
            ppmpById[ppmpId] = await _ppmpLookup.GetAsync(
                ppmpId, cancellationToken);
        }

        return ppmpById;
    }

    private async Task<IReadOnlyDictionary<Guid, string>>
        LoadCreatorNamesAsync(
            IReadOnlyDictionary<Guid, ApprovalPpmpInfo?> ppmpById,
            CancellationToken cancellationToken)
    {
        var creatorIds = ppmpById.Values
            .Where(ppmp => ppmp?.CreatedByEmployeeId is not null)
            .Select(ppmp => ppmp!.CreatedByEmployeeId!.Value)
            .Distinct()
            .ToArray();

        if (creatorIds.Length == 0)
            return new Dictionary<Guid, string>();

        var employees = await _organizationDirectory.GetEmployeesAsync(
            creatorIds, cancellationToken);

        return employees.ToDictionary(
            entry => entry.Key,
            entry => entry.Value.DisplayName);
    }
}
