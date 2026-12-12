namespace Reporting.Domain.Entities;

/// <summary>
/// Monthly Report of Supplies and Materials Issued (RSMI). It is calculated
/// from the persisted warehouse issuance documents, their returns, and their
/// corrections. It stores no inventory balance or stock movement of its own.
/// </summary>
public sealed class MonthlyRsmiReport
{
    public string? EntityName { get; private set; }

    public string? FundCluster { get; private set; }

    public int ReportingYear { get; private set; }

    public int ReportingMonth { get; private set; }

    public DateTime ReportingPeriodStartUtc { get; private set; }

    public DateTime ReportingPeriodEndUtc { get; private set; }

    public string ReportNumber { get; private set; }

    public DateTime ReportDateUtc { get; private set; }

    public decimal TotalQuantityIssued { get; private set; }

    public IReadOnlyCollection<MonthlyRsmiReportLine> Lines { get; private set; }

    public MonthlyRsmiReport(
        string? entityName,
        string? fundCluster,
        int reportingYear,
        int reportingMonth,
        DateTime reportingPeriodStartUtc,
        DateTime reportingPeriodEndUtc,
        string reportNumber,
        DateTime reportDateUtc,
        IReadOnlyCollection<MonthlyRsmiReportLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        EntityName = string.IsNullOrWhiteSpace(entityName)
            ? null
            : entityName.Trim();

        FundCluster = string.IsNullOrWhiteSpace(fundCluster)
            ? null
            : fundCluster.Trim();

        ReportingYear = reportingYear;
        ReportingMonth = reportingMonth;
        ReportingPeriodStartUtc = reportingPeriodStartUtc;
        ReportingPeriodEndUtc = reportingPeriodEndUtc;
        ReportNumber = reportNumber;
        ReportDateUtc = reportDateUtc;
        Lines = lines;
        TotalQuantityIssued = lines.Sum(line => line.QuantityIssued);
    }
}
