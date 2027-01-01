using Reporting.Application.DTOs.Analytics;

namespace Reporting.Application.Interfaces;

public interface IAnalyticsRepository
{
    Task<(DateTime? FromUtc, DateTime? ToUtc)> GetActiveFiscalYearRangeAsync(
        CancellationToken cancellationToken = default);

    Task<Guid?> GetProcessingDepartmentIdAsync(
        CancellationToken cancellationToken = default);

    Task<AnalyticsSummaryResponse> GetSummaryAsync(
        AnalyticsQueryScope scope,
        bool includeInventory,
        bool includeRequisitions,
        bool includeFulfillment,
        CancellationToken cancellationToken = default);

    Task<InventoryAnalyticsResponse> GetInventoryAsync(
        AnalyticsQueryScope scope,
        CancellationToken cancellationToken = default);

    Task<RequisitionAnalyticsResponse> GetRequisitionsAsync(
        AnalyticsQueryScope scope,
        CancellationToken cancellationToken = default);

    Task<FulfillmentAnalyticsResponse> GetFulfillmentAsync(
        AnalyticsQueryScope scope,
        CancellationToken cancellationToken = default);

    Task<DeliveryAnalyticsResponse> GetDeliveryAsync(
        AnalyticsQueryScope scope,
        CancellationToken cancellationToken = default);

    Task<PpmpAnalyticsResponse> GetPpmpAsync(
        AnalyticsQueryScope scope,
        CancellationToken cancellationToken = default);
}
