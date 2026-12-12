namespace Requisitions.Domain.Entities;

/// <summary>
/// One issuance line correction. It records the original quantity of the
/// issuance line and the corrected quantity.
/// </summary>
public sealed class RequisitionIssuanceCorrectionItem
{
    public Guid Id { get; private set; }

    public Guid CorrectionDocumentId { get; private set; }

    public Guid IssuanceItemId { get; private set; }

    /// <summary>
    /// The quantity originally recorded on the issuance line.
    /// </summary>
    public decimal OriginalQuantity { get; private set; }

    /// <summary>
    /// The corrected quantity of the issuance line.
    /// </summary>
    public decimal CorrectedQuantity { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    private RequisitionIssuanceCorrectionItem()
    {
    }

    public RequisitionIssuanceCorrectionItem(
        Guid correctionDocumentId,
        Guid issuanceItemId,
        decimal originalQuantity,
        decimal correctedQuantity)
    {
        if (correctionDocumentId == Guid.Empty)
        {
            throw new ArgumentException(
                "Correction document is required.",
                nameof(correctionDocumentId));
        }

        if (issuanceItemId == Guid.Empty)
        {
            throw new ArgumentException(
                "Issuance item is required.",
                nameof(issuanceItemId));
        }

        if (originalQuantity <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(originalQuantity),
                "Original quantity must be greater than zero.");
        }

        if (correctedQuantity <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(correctedQuantity),
                "Corrected quantity must be greater than zero.");
        }

        if (correctedQuantity == originalQuantity)
        {
            throw new InvalidOperationException(
                "A correction must change the issued quantity.");
        }

        Id = Guid.NewGuid();
        CorrectionDocumentId = correctionDocumentId;
        IssuanceItemId = issuanceItemId;
        OriginalQuantity = originalQuantity;
        CorrectedQuantity = correctedQuantity;
        CreatedAtUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// The difference between the corrected quantity and the original
    /// quantity.
    /// </summary>
    public decimal Difference =>
        CorrectedQuantity - OriginalQuantity;
}
