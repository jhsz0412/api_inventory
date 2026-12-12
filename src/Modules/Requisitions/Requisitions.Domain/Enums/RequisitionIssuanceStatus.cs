namespace Requisitions.Domain.Enums;

/// <summary>
/// Lifecycle of a warehouse issuance document. Documents are created and
/// issued immediately, so <see cref="Draft"/> is reserved for future
/// workflows and is never persisted by the current service.
/// </summary>
public enum RequisitionIssuanceStatus
{
    Draft = 1,
    Issued = 2,
    Cancelled = 3
}
