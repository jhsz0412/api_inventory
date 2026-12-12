namespace Reporting.Domain.Entities;

/// <summary>
/// One stock line of the monthly Report of Supplies and Materials Issued
/// (RSMI). Unit cost and amount are intentionally always zero because this
/// report must not expose inventory valuation.
/// </summary>
public sealed class MonthlyRsmiReportLine
{
    public Guid RequisitionId { get; private set; }

    public string RisNumber { get; private set; }

    public string? ResponsibilityCenterCode { get; private set; }

    /// <summary>
    /// The issuance document reference(s) that produced the quantity. A
    /// requisition may be issued through several documents.
    /// </summary>
    public string ReferenceNumber { get; private set; }

    public string StockNumber { get; private set; }

    public string ItemDescription { get; private set; }

    public string UnitOfMeasure { get; private set; }

    public decimal QuantityIssued { get; private set; }

    public decimal UnitCost { get; private set; }

    public decimal Amount { get; private set; }

    public MonthlyRsmiReportLine(
        Guid requisitionId,
        string risNumber,
        string? responsibilityCenterCode,
        string referenceNumber,
        string stockNumber,
        string itemDescription,
        string unitOfMeasure,
        decimal quantityIssued)
    {
        RequisitionId = requisitionId;
        RisNumber = risNumber;
        ResponsibilityCenterCode = responsibilityCenterCode;
        ReferenceNumber = referenceNumber;
        StockNumber = stockNumber;
        ItemDescription = itemDescription;
        UnitOfMeasure = unitOfMeasure;
        QuantityIssued = quantityIssued;

        // The RSMI is a quantity document only.
        UnitCost = 0m;
        Amount = 0m;
    }
}
