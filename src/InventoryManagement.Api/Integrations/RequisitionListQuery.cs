using Approvals.Infrastructure.Persistence;
using BuildingBlocks.Application.Security;
using Fulfillment.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Organization.Infrastructure.Persistence;
using Planning.Infrastructure.Persistence;
using Requisitions.Application.Contracts;
using Requisitions.Application.DTOs;
using Requisitions.Domain.Enums;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.Api.Integrations;

// Coordinates read-only module projections in the host. Authoring and workflow
// transitions continue to use the existing RequisitionService and coordinators.
public sealed class RequisitionListQuery(
    RequisitionsDbContext requisitions,
    OrganizationDbContext organization,
    PlanningDbContext planning,
    ApprovalsDbContext approvals,
    FulfillmentDbContext fulfillment,
    IAccessContextProvider accessContext) : IRequisitionListQuery
{
    private static readonly string[] ApprovalStatuses = ["NotStarted", "InProgress", "Approved", "Rejected"];
    private static readonly string[] SortColumns = ["requestedAt", "number", "status", "purpose"];

    public async Task<RequisitionListResponse> GetAsync(RequisitionListRequest request, CancellationToken cancellationToken)
    {
        Validate(request);
        var access = await accessContext.GetAsync(cancellationToken);
        if (access is null || (!access.HasGlobalAccess && access.DepartmentId is null))
            return new([], 0, request.Page, request.PageSize, [], []);

        // Match the existing list scope exactly, including for processing staff.
        // The operational queue and assigned-approver detail exception are separate.
        var source = requisitions.Requisitions.AsNoTracking();
        if (!access.HasGlobalAccess)
            source = source.Where(row => row.DepartmentId == access.DepartmentId);

        // Filter choices come only from authorized requisitions, independently of
        // the selected page/filters, so another department's people are not leaked.
        var people = await source.Select(row => new { row.RequestedByEmployeeId, row.ReceivedByEmployeeId })
            .Distinct().ToArrayAsync(cancellationToken);
        var creatorIds = people.Select(row => row.RequestedByEmployeeId).Distinct().ToArray();
        var personIds = creatorIds.Concat(people.Where(row => row.ReceivedByEmployeeId.HasValue)
            .Select(row => row.ReceivedByEmployeeId!.Value)).Distinct().ToArray();
        var employees = await organization.Employees.AsNoTracking().Where(row => personIds.Contains(row.Id))
            .Select(row => new { row.Id, row.EmployeeNumber, row.FirstName, row.MiddleName, row.LastName })
            .ToArrayAsync(cancellationToken);
        var names = employees.ToDictionary(row => row.Id, row => string.Join(" ",
            new[] { row.FirstName, row.MiddleName, row.LastName }.Where(part => !string.IsNullOrWhiteSpace(part))));
        var yearIds = await source.Select(row => row.FiscalYearId).Distinct().ToArrayAsync(cancellationToken);
        var years = await planning.FiscalYears.AsNoTracking().Where(row => yearIds.Contains(row.Id))
            .Select(row => new { row.Id, row.Code, row.Name }).ToArrayAsync(cancellationToken);

        var query = source;
        var term = request.Search?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(term))
        {
            var matchingPeople = employees.Where(row => names[row.Id].Contains(term, StringComparison.OrdinalIgnoreCase) ||
                row.EmployeeNumber.Contains(term, StringComparison.OrdinalIgnoreCase)).Select(row => row.Id).ToArray();
            query = query.Where(row => row.RequisitionNumber.ToLower().Contains(term) || row.Purpose.ToLower().Contains(term) ||
                matchingPeople.Contains(row.RequestedByEmployeeId) ||
                (row.ReceivedByEmployeeId.HasValue && matchingPeople.Contains(row.ReceivedByEmployeeId.Value)));
        }
        if (!string.IsNullOrEmpty(request.Status))
        {
            var status = Enum.Parse<RequisitionStatus>(request.Status);
            query = query.Where(row => row.Status == status);
        }
        if (request.FiscalYearId is Guid fiscalYearId) query = query.Where(row => row.FiscalYearId == fiscalYearId);
        if (request.CreatorId is Guid creatorId) query = query.Where(row => row.RequestedByEmployeeId == creatorId);
        if (request.FromDate is DateOnly fromDate)
        {
            var from = fromDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(row => row.RequestedAtUtc >= from);
        }
        if (request.ToDate is DateOnly toDate)
        {
            var to = toDate.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
            query = query.Where(row => row.RequestedAtUtc <= to);
        }
        if (!string.IsNullOrEmpty(request.ApprovalStatus))
        {
            var candidateIds = await query.Select(row => row.Id).ToArrayAsync(cancellationToken);
            var approvalQuery = approvals.RequisitionApprovals.AsNoTracking()
                .Where(row => candidateIds.Contains(row.RequisitionId) && !row.IsCancelled);
            approvalQuery = request.ApprovalStatus switch
            {
                "InProgress" => approvalQuery.Where(row => !row.IsCompleted && !row.IsRejected),
                "Approved" => approvalQuery.Where(row => row.IsCompleted && !row.IsRejected),
                "Rejected" => approvalQuery.Where(row => row.IsRejected),
                _ => approvalQuery
            };
            var approvalIds = await approvalQuery.Select(row => row.RequisitionId).ToArrayAsync(cancellationToken);
            query = request.ApprovalStatus == "NotStarted"
                ? query.Where(row => !approvalIds.Contains(row.Id))
                : query.Where(row => approvalIds.Contains(row.Id));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var ordered = (request.SortBy, request.Descending) switch
        {
            ("number", true) => query.OrderByDescending(row => row.RequisitionNumber),
            ("number", false) => query.OrderBy(row => row.RequisitionNumber),
            ("status", true) => query.OrderByDescending(row => row.Status),
            ("status", false) => query.OrderBy(row => row.Status),
            ("purpose", true) => query.OrderByDescending(row => row.Purpose),
            ("purpose", false) => query.OrderBy(row => row.Purpose),
            (_, false) => query.OrderBy(row => row.RequestedAtUtc),
            _ => query.OrderByDescending(row => row.RequestedAtUtc)
        };
        var rows = await ordered.ThenBy(row => row.Id).Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
            .Select(row => new
            {
                row.Id, row.RequisitionNumber, row.Purpose, row.Status, row.DepartmentId,
                row.RequestedByEmployeeId, row.ReceivedByEmployeeId, row.FiscalYearId, row.RequestedAtUtc,
                ItemCount = row.Items.Count,
                RequestedQuantity = row.Items.Sum(item => (decimal?)item.QuantityRequested) ?? 0,
                IssuedQuantity = row.Items.Sum(item => (decimal?)item.FulfilledQuantity) ?? 0
            }).ToArrayAsync(cancellationToken);
        var ids = rows.Select(row => row.Id).ToArray();
        var departmentIds = rows.Select(row => row.DepartmentId).Distinct().ToArray();
        var departments = await organization.Departments.AsNoTracking().Where(row => departmentIds.Contains(row.Id))
            .Select(row => new { row.Id, row.Name }).ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var approvalRows = await approvals.RequisitionApprovals.AsNoTracking().Where(row => ids.Contains(row.RequisitionId) && !row.IsCancelled)
            .Select(row => new { row.RequisitionId, row.IsCompleted, row.IsRejected }).ToArrayAsync(cancellationToken);
        var approvalById = approvalRows.ToDictionary(row => row.RequisitionId,
            row => row.IsRejected ? "Rejected" : row.IsCompleted ? "Approved" : "InProgress");
        var progress = await fulfillment.FulfillmentRecords.AsNoTracking().Where(row => ids.Contains(row.RequisitionId))
            .Select(row => new { row.RequisitionId, row.Status, ReceivedQuantity = row.Items.Sum(item => (decimal?)item.ReceivedQuantity) ?? 0 })
            .ToDictionaryAsync(row => row.RequisitionId, cancellationToken);
        var codes = years.ToDictionary(row => row.Id, row => row.Code);
        return new(rows.Select(row => new RequisitionListItemResponse(
            row.Id, row.RequisitionNumber, row.Purpose, row.Status.ToString(), row.DepartmentId,
            departments.GetValueOrDefault(row.DepartmentId), row.RequestedByEmployeeId,
            names.GetValueOrDefault(row.RequestedByEmployeeId),
            row.ReceivedByEmployeeId is Guid recipientId ? names.GetValueOrDefault(recipientId) : null,
            row.FiscalYearId, codes.GetValueOrDefault(row.FiscalYearId), row.RequestedAtUtc,
            approvalById.GetValueOrDefault(row.Id, "NotStarted"), row.ItemCount,
            progress.GetValueOrDefault(row.Id)?.Status.ToString(), row.RequestedQuantity, row.IssuedQuantity,
            progress.GetValueOrDefault(row.Id)?.ReceivedQuantity ?? 0)).ToArray(), totalCount, request.Page, request.PageSize,
            creatorIds.Select(id => new RequisitionListOption(id, names.GetValueOrDefault(id, id.ToString())))
                .OrderBy(row => row.Label).ToArray(),
            years.OrderByDescending(row => row.Code).Select(row => new RequisitionListOption(row.Id, $"{row.Code} — {row.Name}")).ToArray());
    }

    private static void Validate(RequisitionListRequest request)
    {
        if (request.Page < 1 || request.PageSize is < 1 or > 100 || (long)(request.Page - 1) * request.PageSize > int.MaxValue)
            throw new ArgumentException("Page must be positive and page size must be between 1 and 100.");
        if (request.Search?.Length > 200) throw new ArgumentException("Search cannot exceed 200 characters.");
        if (!string.IsNullOrEmpty(request.Status) && (!Enum.TryParse<RequisitionStatus>(request.Status, out var status) ||
            !Enum.IsDefined(status) || request.Status != status.ToString()))
            throw new ArgumentException("Select a valid requisition status.");
        if (!string.IsNullOrEmpty(request.ApprovalStatus) && !ApprovalStatuses.Contains(request.ApprovalStatus))
            throw new ArgumentException("Select a valid approval status.");
        if (!SortColumns.Contains(request.SortBy)) throw new ArgumentException("Select a valid sort column.");
        if (request.FromDate > request.ToDate) throw new ArgumentException("From date must not be after to date.");
    }
}
