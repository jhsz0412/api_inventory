namespace Requisitions.Domain.Entities;

/// <summary>
/// Warehouse issuance correction document. It records a correction of a
/// previously issued quantity: the original quantity, the corrected
/// quantity, and the responsible employee.
/// </summary>
public sealed class RequisitionIssuanceCorrection
{
    public Guid Id { get; private set; }

    /// <summary>
    /// Backend-generated, immutable reference number (COR-YYYYMM-####).
    /// </summary>
    public string ReferenceNumber { get; private set; } = string.Empty;

    public Guid RequisitionId { get; private set; }

    public Guid IssuanceDocumentId { get; private set; }

    /// <summary>
    /// Client-generated idempotency identifier for the correction request.
    /// A retry of the same request returns this document instead of
    /// creating a second one.
    /// </summary>
    public Guid ClientRequestId { get; private set; }

    /// <summary>
    /// The authenticated employee who processed the correction.
    /// </summary>
    public Guid CorrectedByEmployeeId { get; private set; }

    public DateTime CorrectedAtUtc { get; private set; }

    public string? Remarks { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<RequisitionIssuanceCorrectionItem> Items =>
        _items.AsReadOnly();

    private readonly List<RequisitionIssuanceCorrectionItem> _items = [];

    private RequisitionIssuanceCorrection()
    {
    }

    public RequisitionIssuanceCorrection(
        string referenceNumber,
        Guid requisitionId,
        Guid issuanceDocumentId,
        Guid clientRequestId,
        Guid correctedByEmployeeId,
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

        if (correctedByEmployeeId == Guid.Empty)
        {
            throw new ArgumentException(
                "Correcting employee is required.",
                nameof(correctedByEmployeeId));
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
        CorrectedByEmployeeId = correctedByEmployeeId;
        CorrectedAtUtc = DateTime.UtcNow;
        Remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
        CreatedAtUtc = DateTime.UtcNow;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void AddItem(RequisitionIssuanceCorrectionItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item.CorrectionDocumentId != Id)
            throw new ArgumentException(
                "The item belongs to a different correction document.",
                nameof(item));

        if (_items.Any(existing =>
                existing.IssuanceItemId == item.IssuanceItemId))
        {
            throw new InvalidOperationException(
                "This issuance item is already included in the " +
                "correction document.");
        }

        _items.Add(item);
    }
}
