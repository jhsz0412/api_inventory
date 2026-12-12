using Requisitions.Domain.Enums;

namespace Requisitions.Domain.Entities;

/// <summary>
/// Warehouse Issuance Document. It records the warehouse's actual release of
/// stock against an approved Requisition / RIS and remains the auditable link
/// between the RIS and the Inventory StockOut transactions.
/// </summary>
public sealed class RequisitionIssuance
{
    public Guid Id { get; private set; }

    /// <summary>
    /// Backend-generated, immutable issuance number (ISS-YYYYMM-####).
    /// </summary>
    public string IssuanceNumber { get; private set; } = string.Empty;

    public Guid RequisitionId { get; private set; }

    /// <summary>
    /// Client-generated idempotency identifier for the issuance request. A
    /// retry of the same request returns this document instead of creating a
    /// second one. Historical Phase 4 documents have no value.
    /// </summary>
    public Guid? ClientRequestId { get; private set; }

    /// <summary>
    /// The authenticated warehouse employee who performed the issuance.
    /// </summary>
    public Guid IssuedByEmployeeId { get; private set; }

    public DateTime IssuedAtUtc { get; private set; }

    public RequisitionIssuanceStatus Status { get; private set; } =
        RequisitionIssuanceStatus.Draft;

    public string? Remarks { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<RequisitionIssuanceItem> Items =>
        _items.AsReadOnly();

    private readonly List<RequisitionIssuanceItem> _items = [];

    private RequisitionIssuance()
    {
    }

    public RequisitionIssuance(
        string issuanceNumber,
        Guid requisitionId,
        Guid issuedByEmployeeId,
        Guid clientRequestId,
        string? remarks = null)
    {
        if (string.IsNullOrWhiteSpace(issuanceNumber))
            throw new ArgumentException(
                "Issuance number is required.",
                nameof(issuanceNumber));

        if (issuanceNumber.Trim().Length > 30)
            throw new ArgumentException(
                "Issuance number cannot exceed 30 characters.",
                nameof(issuanceNumber));

        if (requisitionId == Guid.Empty)
            throw new ArgumentException(
                "Requisition is required.",
                nameof(requisitionId));

        if (issuedByEmployeeId == Guid.Empty)
            throw new ArgumentException(
                "Issuing employee is required.",
                nameof(issuedByEmployeeId));

        if (clientRequestId == Guid.Empty)
            throw new ArgumentException(
                "A request idempotency identifier is required.",
                nameof(clientRequestId));

        if (remarks?.Trim().Length > 500)
            throw new ArgumentException(
                "Remarks cannot exceed 500 characters.",
                nameof(remarks));

        var now = DateTime.UtcNow;

        Id = Guid.NewGuid();
        IssuanceNumber = issuanceNumber.Trim();
        RequisitionId = requisitionId;
        ClientRequestId = clientRequestId;
        IssuedByEmployeeId = issuedByEmployeeId;
        IssuedAtUtc = now;
        Status = RequisitionIssuanceStatus.Draft;
        Remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
        CreatedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void AddItem(RequisitionIssuanceItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item.IssuanceDocumentId != Id)
            throw new ArgumentException(
                "The item belongs to a different issuance document.",
                nameof(item));

        if (_items.Any(existing =>
                existing.RequisitionItemId == item.RequisitionItemId))
            throw new InvalidOperationException(
                "This requisition item is already included in the issuance document.");

        if (_items.Any(existing =>
                existing.InventoryItemId == item.InventoryItemId &&
                existing.StorageLocationId == item.StorageLocationId))
            throw new InvalidOperationException(
                "This inventory item and storage location are already included " +
                "in the issuance document.");

        _items.Add(item);
    }

    public void MarkIssued()
    {
        if (Status != RequisitionIssuanceStatus.Draft)
            throw new InvalidOperationException(
                "Only draft issuance documents can be issued.");

        if (_items.Count == 0)
            throw new InvalidOperationException(
                "An issuance document must contain at least one item.");

        var now = DateTime.UtcNow;

        Status = RequisitionIssuanceStatus.Issued;
        IssuedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void Cancel(string? remarks = null)
    {
        if (Status != RequisitionIssuanceStatus.Issued)
            throw new InvalidOperationException(
                "Only issued documents can be cancelled.");

        if (remarks?.Trim().Length > 500)
            throw new ArgumentException(
                "Remarks cannot exceed 500 characters.",
                nameof(remarks));

        Status = RequisitionIssuanceStatus.Cancelled;
        Remarks = string.IsNullOrWhiteSpace(remarks) ? Remarks : remarks.Trim();
        UpdatedAtUtc = DateTime.UtcNow;
    }
}
