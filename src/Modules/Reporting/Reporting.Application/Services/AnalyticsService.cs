using BuildingBlocks.Application.Security;
using Reporting.Application.DTOs.Analytics;
using Reporting.Application.Interfaces;

namespace Reporting.Application.Services;

/// <summary>
/// Resolves security scope and filter defaults for descriptive analytics.
/// All metric calculations live in the repository; this service only
/// authorizes, validates and selects which sections a caller may read.
/// </summary>
public sealed class AnalyticsService : IAnalyticsService
{
    private const string PermissionInventoryStockRead = "inventory.stock.read";
    private const string PermissionRequisitionsRead = "requisitions.read";
    private const string PermissionFulfillmentRead = "fulfillment.read";

    private readonly IAnalyticsRepository _repository;
    private readonly IAccessContextProvider _accessContextProvider;
    private readonly AnalyticsOptions _options;

    public AnalyticsService(
        IAnalyticsRepository repository,
        IAccessContextProvider accessContextProvider,
        AnalyticsOptions options)
    {
        _repository = repository;
        _accessContextProvider = accessContextProvider;
        _options = options;
    }

    public async Task<AnalyticsSummaryResponse> GetSummaryAsync(
        AnalyticsFilterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var access = await _accessContextProvider.GetAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException(
                "You do not have access to analytics.");

        var scope = await ResolveScopeAsync(
            request,
            access,
            cancellationToken);

        var includeInventory = access.HasPermission(PermissionInventoryStockRead);
        var includeRequisitions = access.HasPermission(PermissionRequisitionsRead);
        var includeFulfillment = access.HasPermission(PermissionFulfillmentRead);

        return await _repository.GetSummaryAsync(
            scope,
            includeInventory,
            includeRequisitions,
            includeFulfillment,
            cancellationToken);
    }

    public async Task<InventoryAnalyticsResponse> GetInventoryAsync(
        AnalyticsFilterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var access = await _accessContextProvider.GetAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException(
                "You do not have access to analytics.");

        var scope = await ResolveScopeAsync(request, access, cancellationToken);

        return await _repository.GetInventoryAsync(scope, cancellationToken);
    }

    public async Task<RequisitionAnalyticsResponse> GetRequisitionsAsync(
        AnalyticsFilterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var access = await _accessContextProvider.GetAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException(
                "You do not have access to analytics.");

        var scope = await ResolveScopeAsync(request, access, cancellationToken);

        return await _repository.GetRequisitionsAsync(scope, cancellationToken);
    }

    public async Task<FulfillmentAnalyticsResponse> GetFulfillmentAsync(
        AnalyticsFilterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var access = await _accessContextProvider.GetAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException(
                "You do not have access to analytics.");

        var scope = await ResolveScopeAsync(request, access, cancellationToken);

        return await _repository.GetFulfillmentAsync(scope, cancellationToken);
    }

    public async Task<DeliveryAnalyticsResponse> GetDeliveryAsync(
        AnalyticsFilterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var access = await _accessContextProvider.GetAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException(
                "You do not have access to analytics.");

        var scope = await ResolveScopeAsync(request, access, cancellationToken);

        return await _repository.GetDeliveryAsync(scope, cancellationToken);
    }

    public async Task<PpmpAnalyticsResponse> GetPpmpAsync(
        AnalyticsFilterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var access = await _accessContextProvider.GetAsync(cancellationToken)
            ?? throw new UnauthorizedAccessException(
                "You do not have access to analytics.");

        var scope = await ResolveScopeAsync(request, access, cancellationToken);

        return await _repository.GetPpmpAsync(scope, cancellationToken);
    }

    public async Task<AnalyticsQueryScope> ResolveScopeAsync(
        AnalyticsFilterRequest request,
        AccessContext access,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(access);

        var processingDepartmentId =
            await _repository.GetProcessingDepartmentIdAsync(cancellationToken);

        var isGlobal = access.HasGlobalAccess;
        var isProcessing = !isGlobal &&
            access.DepartmentId.HasValue &&
            processingDepartmentId.HasValue &&
            access.DepartmentId.Value == processingDepartmentId.Value;

        string accessScope;

        if (isGlobal)
        {
            accessScope = "Global";
        }
        else
        {
            if (access.DepartmentId is not Guid departmentId)
            {
                throw new UnauthorizedAccessException(
                    "You do not have department-scoped analytics access.");
            }

            // A caller-supplied department filter must never widen access.
            if (request.DepartmentId.HasValue &&
                request.DepartmentId.Value != departmentId)
            {
                throw new UnauthorizedAccessException(
                    "You cannot view analytics for another department.");
            }

            accessScope = isProcessing
                ? "ProcessingDepartment"
                : "RequestingDepartment";
        }

        // Global users may narrow by any department; other users are always
        // restricted to their own department for department-owned sections.
        var effectiveDepartmentId = isGlobal
            ? request.DepartmentId
            : access.DepartmentId;

        var (fromUtc, toUtc) = await ResolvePeriodAsync(
            request.FromUtc,
            request.ToUtc,
            cancellationToken);

        var spanDays = (toUtc.Date - fromUtc.Date).TotalDays;

        var grouping = spanDays <= 31
            ? "daily"
            : spanDays <= 180
                ? "weekly"
                : "monthly";

        return new AnalyticsQueryScope(
            accessScope,
            isGlobal,
            isProcessing,
            isGlobal || isProcessing,
            effectiveDepartmentId,
            fromUtc,
            toUtc,
            request.FiscalYearId,
            request.CategoryId,
            request.WarehouseId,
            grouping);
    }

    private async Task<(DateTime FromUtc, DateTime ToUtc)> ResolvePeriodAsync(
        DateTime? requestedFromUtc,
        DateTime? requestedToUtc,
        CancellationToken cancellationToken)
    {
        var today = DateTime.UtcNow.Date;

        var (fiscalFrom, fiscalTo) =
            await _repository.GetActiveFiscalYearRangeAsync(cancellationToken);

        var defaultFrom = fiscalFrom.HasValue
            ? DateTime.SpecifyKind(fiscalFrom.Value.Date, DateTimeKind.Utc)
            : new DateTime(today.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        var defaultTo = fiscalTo.HasValue
            ? new DateTime(
                fiscalTo.Value.Date.Year,
                fiscalTo.Value.Date.Month,
                fiscalTo.Value.Date.Day,
                23, 59, 59, DateTimeKind.Utc)
            : new DateTime(today.Year, 12, 31, 23, 59, 59, DateTimeKind.Utc);

        var fromUtc = requestedFromUtc.HasValue
            ? NormalizeUtc(requestedFromUtc.Value)
            : defaultFrom;

        var toUtc = requestedToUtc.HasValue
            ? NormalizeUtc(requestedToUtc.Value)
            : defaultTo;

        if (fromUtc > toUtc)
        {
            throw new ArgumentException(
                "The start date must not be later than the end date.");
        }

        var maxDays = _options.MaxRangeDays > 0
            ? _options.MaxRangeDays
            : 730;

        if ((toUtc.Date - fromUtc.Date).TotalDays > maxDays)
        {
            throw new ArgumentException(
                $"The selected date range cannot exceed {maxDays} days.");
        }

        return (fromUtc, toUtc);
    }

    private static DateTime NormalizeUtc(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
    }
}

/// <summary>
/// Configurable analytics limits. Bound from the "Analytics" configuration
/// section; the default maximum query span is 730 days.
/// </summary>
public sealed class AnalyticsOptions
{
    public int MaxRangeDays { get; init; } = 730;
}
