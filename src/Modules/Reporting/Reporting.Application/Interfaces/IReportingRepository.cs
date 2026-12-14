using Reporting.Application.DTOs;
using Reporting.Domain.Entities;

namespace Reporting.Application.Interfaces;

public interface IReportingRepository
{
    Task<IReadOnlyCollection<InventoryStockReport>>
        GetInventoryStockReportAsync(
            Guid? inventoryItemId = null,
            Guid? warehouseId = null,
            Guid? storageLocationId = null,
            CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<LowStockReport>>
        GetLowStockReportAsync(
            CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<StockMovementReport>>
        GetStockMovementReportAsync(
            Guid? inventoryItemId = null,
            DateTime? fromUtc = null,
            DateTime? toUtc = null,
            CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the requisition report lines.
    /// </summary>
    /// <param name="request">The caller-supplied report filters.</param>
    /// <param name="departmentId">
    /// Department ownership scope. When a value is supplied, only requisitions
    /// of that department are counted. <see langword="null"/> means no
    /// department restriction (the caller has cross-department access).
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyCollection<RequisitionReport>>
    GetRequisitionReportAsync(
        RequisitionReportRequest request,
        Guid? departmentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the delivery report lines.
    /// </summary>
    /// <param name="request">The caller-supplied report filters.</param>
    /// <param name="departmentId">
    /// Department ownership scope. A delivery is department-owned when the
    /// requisition it was created from belongs to the department. When a value
    /// is supplied, only deliveries of that department are counted.
    /// <see langword="null"/> means no department restriction.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyCollection<DeliveryReport>> GetDeliveryReportAsync(
        DeliveryReportRequest request,
        Guid? departmentId,
        CancellationToken cancellationToken = default);

    Task<MonthlyRsmiReport> GetMonthlyRsmiReportAsync(
        MonthlyRsmiReportRequest request,
        CancellationToken cancellationToken = default);

    Task<InventoryOverviewSummary> GetInventoryOverviewSummaryAsync(
    CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns requisition counts grouped by status.
    /// </summary>
    /// <param name="departmentId">
    /// Department ownership scope. When a value is supplied, the group counts
    /// only include requisitions of that department. <see langword="null"/>
    /// means no department restriction.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyCollection<RequisitionStatusSummary>>
    GetRequisitionStatusSummaryAsync(
        Guid? departmentId,
        CancellationToken cancellationToken = default);
}
