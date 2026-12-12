namespace Requisitions.Domain.Entities;

/// <summary>
/// Warehouse return document. It records the return of previously issued
/// quantities against a warehouse issuance document.
/// </summary>
public sealed class RequisitionIssuanceReturn
{
    public Guid Id { get; private set; }

    /// <summary>
    /// Backend-generated, immutable reference number (RTR-YYYYMM-####).
    /// </summary>
    public string ReferenceNumber { get; private set; } = string.Empty;

    public Guid RequisitionId { get; private set; }

    public Guid IssuanceDocumentId { get; private set; }

    /// <summary>
    /// Client-generated idempotency identifier for the return request. A
    /// retry of the same request returns this document instead of creating
    /// a second one.
    /// </summary>
    public Guid ClientRequestId { get; private set; }

    /// <summary>
    /// The authenticated employee who processed the return.
    /// </summary>
    public Guid ReturnedByEmployeeId { get; private set; }

    public DateTime ReturnedAtUtc { get; private set; }

    public string? Remarks { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<RequisitionIssuanceReturnItem> Items =>
        _items.AsReadOnly();

    private readonly List<RequisitionIssuanceReturnItem> _items = [];

    private RequisitionIssuanceReturn()
    {
    }

    public RequisitionIssuanceReturn(
        string referenceNumber,
        Guid requisitionId,
        Guid issuanceDocumentId,
        Guid clientRequestId,
        Guid returnedByEmployeeId,
        string? remarks = null)
    {
        if (string.IsNullOrWhiteSpace(referenceNumber))
        {
            throw new ArgumentException(
                "Reference number is required.",
                nameof(referenceNumber));
        }

        if (referenceNumber.Trim().Length > 30)
        {
            throw new ArgumentException(
                "Reference number cannot exceed 30 characters.",
                nameof(referenceNumber));
        }

        if (requisitionId == Guid.Empty)
        {
            throw new ArgumentException(
                "Requisition is required.",
                nameof(requisitionId));
        }

        if (issuanceDocumentId == Guid.Empty)
        {
            throw new ArgumentException(
                "Issuance document is required.",
                nameof(issuanceDocumentId));
        }

        if (clientRequestId == Guid.Empty)
        {
            throw new ArgumentException(
                "A request idempotency identifier is required.",
                nameof(clientRequestId));
        }

        if (returnedByEmployeeId == Guid.Empty)
        {
            throw new ArgumentException(
                "Returning employee is required.",
                nameof(returnedByEmployeeId));
        }

        if (remarks?.Trim().Length > 500)
        {
            throw new ArgumentException(
                "Remarks cannot exceed 500 characters.",
                nameof(remarks));
        }

        Id = Guid.NewGuid();
        ReferenceNumber = referenceNumber.Trim();
        RequisitionId = requisitionId;
        IssuanceDocumentId = issuanceDocumentId;
        ClientRequestId = clientRequestId;
        ReturnedByEmployeeId = returnedByEmployeeId;
        ReturnedAtUtc = DateTime.UtcNow;
        Remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
        CreatedAtUtc = DateTime.UtcNow;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void AddItem(RequisitionIssuanceReturnItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item.ReturnDocumentId != Id)
            throw new ArgumentException(
                "The item belongs to a different return document.",
                nameof(item));

        if (_items.Any(existing =>
                existing.IssuanceItemId == item.IssuanceItemId))
        {
            throw new InvalidOperationException(
                "This issuance item is already included in the return " +
                "document.");
        }

        _items.Add(item);
    }
}
