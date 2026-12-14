using BuildingBlocks.Application.Security;
using Reporting.Application.DTOs;
using Reporting.Application.Interfaces;
using Reporting.Domain.Entities;

namespace Reporting.Application.Services;

/// <summary>
/// Runs the reporting use cases and applies the department-isolation rules.
/// </summary>
/// <remarks>
/// Reports fall into two groups:
/// <list type="bullet">
/// <item>
/// Shared inventory reports (stock, low stock, stock movements, inventory
/// overview, and the monthly RSMI). Warehouse stock is shared data, so these
/// reports are not department-filtered. They are still protected by their
/// functional permission.
/// </item>
/// <item>
/// Department-owned reports (requisition report, delivery report, and the
/// requisition status summary). These only expose the caller's own department
/// unless the caller holds <c>data.global.read</c>.
/// </item>
/// </list>
/// A missing access context or a missing department denies department-owned
/// reports. The caller-supplied department filter never widens access; a filter
/// for another department is denied instead of being trusted.
/// </remarks>
public sealed class ReportingService : IReportingService
{
    private readonly IReportingRepository _repository;
    private readonly IAccessContextProvider _accessContextProvider;

    public ReportingService(
        IReportingRepository repository,
        IAccessContextProvider accessContextProvider)
    {
        _repository = repository;
        _accessContextProvider = accessContextProvider;
    }

    public async Task<IReadOnlyCollection<InventoryStockReport>>
        GetInventoryStockReportAsync(
            InventoryStockReportRequest request,
            CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await _repository.GetInventoryStockReportAsync(
            request.InventoryItemId,
            request.WarehouseId,
            request.StorageLocationId,
            cancellationToken);
    }

    public async Task<IReadOnlyCollection<LowStockReport>>
        GetLowStockReportAsync(
            CancellationToken cancellationToken = default)
        {
            return await _repository.GetLowStockReportAsync(
                cancellationToken);
        }

    public async Task<IReadOnlyCollection<StockMovementReport>>
    GetStockMovementReportAsync(
        Guid? inventoryItemId = null,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        CancellationToken cancellationToken = default)
    {
        if (fromUtc.HasValue &&
            toUtc.HasValue &&
            fromUtc.Value > toUtc.Value)
        {
            throw new ArgumentException(
                "The start date must not be later than the end date.");
        }

        return await _repository.GetStockMovementReportAsync(
            inventoryItemId,
            fromUtc,
            toUtc,
            cancellationToken);
    }

    public async Task<IReadOnlyCollection<RequisitionReport>>
    GetRequisitionReportAsync(
        RequisitionReportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var scope = await ResolveDepartmentScopeAsync(
            request.DepartmentId,
            cancellationToken);

        if (!scope.IsAllowed)
            return [];

        return await _repository.GetRequisitionReportAsync(
            request,
            scope.DepartmentId,
            cancellationToken);
    }

    public async Task<IReadOnlyCollection<DeliveryReport>> GetDeliveryReportAsync(
    DeliveryReportRequest request,
    CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var scope = await ResolveDepartmentScopeAsync(
            requestedDepartmentId: null,
            cancellationToken);

        if (!scope.IsAllowed)
            return [];

        return await _repository.GetDeliveryReportAsync(
            request,
            scope.DepartmentId,
            cancellationToken);
    }

    public async Task<MonthlyRsmiReport> GetMonthlyRsmiReportAsync(
        MonthlyRsmiReportRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The RSMI is a shared warehouse document report. Issuances are
        // warehouse activity, not department-owned data, so it stays
        // unrestricted by department and is guarded by reports.rsmi.read only.
        if (request.Month is < 1 or > 12)
        {
            throw new ArgumentException(
                "The reporting month must be between 1 and 12.",
                nameof(request));
        }

        if (request.Year is < 1 or > 9999)
        {
            throw new ArgumentException(
                "The reporting year must be between 1 and 9999.",
                nameof(request));
        }

        return await _repository.GetMonthlyRsmiReportAsync(
            request,
            cancellationToken);
    }

    public async Task<InventoryOverviewSummary>
    GetInventoryOverviewSummaryAsync(
        CancellationToken cancellationToken = default)
    {
        return await _repository.GetInventoryOverviewSummaryAsync(
            cancellationToken);
    }

    public async Task<IReadOnlyCollection<RequisitionStatusSummary>>
    GetRequisitionStatusSummaryAsync(
        CancellationToken cancellationToken = default)
    {
        // The status summary aggregates department-owned requisitions, so the
        // source rows are filtered before the counts are calculated. Aggregates
        // must never include a department the caller may not read.
        var scope = await ResolveDepartmentScopeAsync(
            requestedDepartmentId: null,
            cancellationToken);

        if (!scope.IsAllowed)
            return [];

        return await _repository.GetRequisitionStatusSummaryAsync(
            scope.DepartmentId,
            cancellationToken);
    }

    /// <summary>
    /// Resolves the department ownership scope for a department-owned report.
    /// </summary>
    /// <param name="requestedDepartmentId">
    /// Department filter supplied by the caller, when the report accepts one.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>
    /// A denied scope when the caller cannot read department-owned data, or the
    /// allowed scope where <see cref="DepartmentScope.DepartmentId"/> is
    /// <see langword="null"/> for cross-department access.
    /// </returns>
    private async Task<DepartmentScope> ResolveDepartmentScopeAsync(
        Guid? requestedDepartmentId,
        CancellationToken cancellationToken)
    {
        var access = await _accessContextProvider.GetAsync(cancellationToken);

        // A missing access context never means "read everything".
        if (access is null)
            return DepartmentScope.Denied;

        if (access.HasGlobalAccess)
        {
            // Cross-department reads may still narrow the result to one
            // department, but only because the caller already holds
            // data.global.read.
            return new DepartmentScope(true, requestedDepartmentId);
        }

        // Without a department the caller has no department-scoped access.
        if (access.DepartmentId is not Guid departmentId)
            return DepartmentScope.Denied;

        // A filter for another department is denied, never silently trusted or
        // silently replaced.
        if (requestedDepartmentId.HasValue &&
            requestedDepartmentId.Value != departmentId)
        {
            return DepartmentScope.Denied;
        }

        return new DepartmentScope(true, departmentId);
    }

    private readonly record struct DepartmentScope(bool IsAllowed, Guid? DepartmentId)
    {
        public static DepartmentScope Denied { get; } = new(false, null);
    }
}
