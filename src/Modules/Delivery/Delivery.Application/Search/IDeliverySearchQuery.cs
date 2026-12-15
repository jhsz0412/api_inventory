namespace Delivery.Application.Search;

public sealed record DeliverySearchResult(
    Guid Id,
    string DeliveryNumber,
    Guid RequisitionId,
    string? RequisitionNumber,
    string Status,
    string? Remarks);

/// <summary>
/// Read-only delivery search. Department scope follows the existing delivery
/// rule: data.global.read allows cross-department reads; otherwise only
/// deliveries for the caller's department requisitions are visible.
/// </summary>
public interface IDeliverySearchQuery
{
    Task<IReadOnlyList<DeliverySearchResult>> SearchAsync(
        string query,
        Guid? departmentId,
        bool hasGlobalAccess,
        int limit,
        CancellationToken cancellationToken = default);
}
