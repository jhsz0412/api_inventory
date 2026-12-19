using Fulfillment.Application.DTOs;

namespace Fulfillment.Application.Contracts;

/// <summary>
/// Read-only inventory metrics, stock movements and recent requisition
/// activity for the fulfillment dashboard. Implemented in the API host so
/// Fulfillment never reads Inventory, Requisitions or Organization DbContexts
/// directly.
///
/// A <see cref="RequestingDepartmentId"/> of <see langword="null"/> means the
/// caller has operational or global visibility. When a department id is
/// supplied, recent requisition activity and stock movements are restricted to
/// requisitions owned by that department. Inventory totals remain shared
/// operational data.
/// </summary>
public interface IFulfillmentDashboardInventorySource
{
    Task<FulfillmentDashboardInventoryResponse> GetAsync(
        Guid? requestingDepartmentId,
        CancellationToken cancellationToken = default);
}
