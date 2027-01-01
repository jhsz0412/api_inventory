using Reporting.Application.DTOs.Analytics;

namespace Reporting.Application.Interfaces;

public interface IAnalyticsService
{
    Task<AnalyticsSummaryResponse> GetSummaryAsync(
        AnalyticsFilterRequest request,
        CancellationToken cancellationToken = default);

    Task<InventoryAnalyticsResponse> GetInventoryAsync(
        AnalyticsFilterRequest request,
        CancellationToken cancellationToken = default);

    Task<RequisitionAnalyticsResponse> GetRequisitionsAsync(
        AnalyticsFilterRequest request,
        CancellationToken cancellationToken = default);

    Task<FulfillmentAnalyticsResponse> GetFulfillmentAsync(
        AnalyticsFilterRequest request,
        CancellationToken cancellationToken = default);

    Task<DeliveryAnalyticsResponse> GetDeliveryAsync(
        AnalyticsFilterRequest request,
        CancellationToken cancellationToken = default);

    Task<PpmpAnalyticsResponse> GetPpmpAsync(
        AnalyticsFilterRequest request,
        CancellationToken cancellationToken = default);
}
