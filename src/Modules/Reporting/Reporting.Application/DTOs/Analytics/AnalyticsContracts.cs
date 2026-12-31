namespace Reporting.Application.DTOs.Analytics;

/// <summary>
/// Query filters shared by all descriptive analytics endpoints. All filters
/// are optional; the service resolves secure defaults and scope.
/// </summary>
public sealed class AnalyticsFilterRequest
{
    public DateTime? FromUtc { get; init; }

    public DateTime? ToUtc { get; init; }

    public Guid? FiscalYearId { get; init; }

    public Guid? DepartmentId { get; init; }

    public Guid? CategoryId { get; init; }

    public Guid? WarehouseId { get; init; }
}

/// <summary>
/// Resolved, server-validated analytics query. DepartmentId is the effective
/// ownership filter; null means cross-department access granted only to global
/// users. Internal to the backend.
/// </summary>
public sealed record AnalyticsQueryScope(
    string AccessScope,
    bool IsGlobal,
    bool IsProcessingDepartment,
    bool IncludeAllForOperations,
    Guid? DepartmentId,
    DateTime FromUtc,
    DateTime ToUtc,
    Guid? FiscalYearId,
    Guid? CategoryId,
    Guid? WarehouseId,
    string Grouping);

public sealed record AnalyticsInsightResponse(
    string Kind,
    string Message);

public sealed record AnalyticsSummaryResponse(
    string AccessScope,
    DateTime FromUtc,
    DateTime ToUtc,
    decimal? StockIssuedQuantity,
    decimal? StockReceivedQuantity,
    int? RequisitionsSubmitted,
    int? LowStockItems,
    decimal? FulfillmentCompletionRate,
    int? CompletedFulfillments,
    int? AcceptedFulfillments,
    IReadOnlyCollection<AnalyticsInsightResponse> Insights);

public sealed record AnalyticsStatusCountResponse(
    string Label,
    int Count);

public sealed record AnalyticsSeriesPointResponse(
    DateTime PeriodStartUtc,
    string Label,
    decimal PrimaryQuantity,
    decimal SecondaryQuantity);

public sealed record InventoryAnalyticsResponse(
    string AccessScope,
    DateTime FromUtc,
    DateTime ToUtc,
    string Grouping,
    int TotalRegisteredItems,
    decimal TotalAvailableQuantity,
    int LowStockItems,
    int OutOfStockItems,
    decimal StockReceivedQuantity,
    decimal StockIssuedQuantity,
    decimal StockAdjustedQuantity,
    decimal StockReturnedQuantity,
    decimal? InventoryTurnover,
    IReadOnlyCollection<AnalyticsSeriesPointResponse> MovementTrend,
    IReadOnlyCollection<AnalyticsCategoryDistributionResponse> CategoryDistribution,
    IReadOnlyCollection<InventoryTopIssuedItemResponse> TopIssuedItems,
    IReadOnlyCollection<AnalyticsStatusCountResponse> StockHealth,
    IReadOnlyCollection<AnalyticsWarehouseStockResponse> WarehouseDistribution,
    IReadOnlyCollection<AnalyticsUnitQuantityResponse> QuantityByUnit);

public sealed record AnalyticsCategoryDistributionResponse(
    Guid CategoryId,
    string CategoryName,
    int ItemCount);

public sealed record InventoryTopIssuedItemResponse(
    Guid InventoryItemId,
    string ItemCode,
    string StockNumber,
    string ItemName,
    string UnitOfMeasure,
    decimal QuantityIssued);

public sealed record AnalyticsWarehouseStockResponse(
    Guid WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    decimal QuantityOnHand);

public sealed record AnalyticsUnitQuantityResponse(
    string UnitOfMeasure,
    decimal StockReceivedQuantity,
    decimal StockIssuedQuantity);

public sealed record RequisitionAnalyticsResponse(
    string AccessScope,
    DateTime FromUtc,
    DateTime ToUtc,
    string Grouping,
    int TotalSubmitted,
    int Approved,
    int Rejected,
    int Pending,
    int Cancelled,
    decimal? ApprovalRate,
    double? AverageApprovalHours,
    int ApprovalSampleCount,
    bool DepartmentComparisonAvailable,
    IReadOnlyCollection<AnalyticsSeriesPointResponse> VolumeTrend,
    IReadOnlyCollection<AnalyticsStatusCountResponse> StatusDistribution,
    IReadOnlyCollection<AnalyticsDepartmentCountResponse> DepartmentComparison,
    IReadOnlyCollection<RequisitionTopItemResponse> TopRequestedItems);

public sealed record AnalyticsDepartmentCountResponse(
    Guid DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    int Count);

public sealed record RequisitionTopItemResponse(
    Guid InventoryItemId,
    string ItemCode,
    string StockNumber,
    string ItemName,
    string UnitOfMeasure,
    decimal QuantityRequested);

public sealed record FulfillmentAnalyticsResponse(
    string AccessScope,
    DateTime FromUtc,
    DateTime ToUtc,
    string Grouping,
    int AcceptedRecords,
    int CompletedRecords,
    decimal? CompletionRate,
    double? AverageProcessingHours,
    int DurationSampleCount,
    IReadOnlyCollection<AnalyticsSeriesPointResponse> CompletionTrend,
    IReadOnlyCollection<AnalyticsStatusCountResponse> StatusDistribution,
    IReadOnlyCollection<AnalyticsDurationPointResponse> DurationByMonth);

public sealed record AnalyticsDurationPointResponse(
    DateTime PeriodStartUtc,
    string Label,
    double? AverageHours,
    int SampleCount);

public sealed record DeliveryAnalyticsResponse(
    string AccessScope,
    DateTime FromUtc,
    DateTime ToUtc,
    string Grouping,
    int DispatchedDeliveries,
    int FullyReceivedDeliveries,
    int PartiallyReceivedDeliveries,
    int OutstandingDeliveries,
    int TotalReceivingExceptions,
    int OpenExceptions,
    int UnderReviewExceptions,
    int ResolvedExceptions,
    IReadOnlyCollection<AnalyticsSeriesPointResponse> Trend,
    IReadOnlyCollection<AnalyticsStatusCountResponse> ExceptionDistribution);

public sealed record PpmpAnalyticsResponse(
    string AccessScope,
    DateTime FromUtc,
    DateTime ToUtc,
    int ApprovedPpmps,
    decimal PlannedQuantity,
    decimal UtilizedQuantity,
    decimal RemainingQuantity,
    decimal? UtilizationPercentage,
    bool DepartmentComparisonAvailable,
    IReadOnlyCollection<PpmpFiscalYearUtilizationResponse> ByFiscalYear,
    IReadOnlyCollection<PpmpDepartmentUtilizationResponse> ByDepartment,
    IReadOnlyCollection<PpmpTopItemUtilizationResponse> TopItems,
    IReadOnlyCollection<AnalyticsStatusCountResponse> UtilizationStatus);

public sealed record PpmpFiscalYearUtilizationResponse(
    Guid FiscalYearId,
    string FiscalYearCode,
    string FiscalYearName,
    decimal PlannedQuantity,
    decimal UtilizedQuantity,
    decimal? UtilizationPercentage);

public sealed record PpmpDepartmentUtilizationResponse(
    Guid DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    decimal PlannedQuantity,
    decimal UtilizedQuantity,
    decimal? UtilizationPercentage);

public sealed record PpmpTopItemUtilizationResponse(
    Guid InventoryItemId,
    string ItemCode,
    string StockNumber,
    string ItemName,
    string UnitOfMeasure,
    decimal ApprovedQuantity,
    decimal UtilizedQuantity,
    decimal? UtilizationPercentage);
