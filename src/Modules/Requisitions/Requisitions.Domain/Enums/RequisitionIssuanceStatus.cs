namespace Requisitions.Domain.Enums;

/// <summary>
/// Lifecycle of a warehouse issuance document. Phase 4 only creates documents
/// that are issued immediately, so <see cref="Draft"/> exists for future
/// partial-issuance workflows and is never persisted by the current service.
/// </summary>
public enum RequisitionIssuanceStatus
{
    Draft = 1,
    Issued = 2,
    Cancelled = 3
}
