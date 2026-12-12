namespace Reporting.Application.DTOs;

/// <summary>
/// Reporting period of the monthly RSMI. Entity name and fund cluster are
/// report header metadata because the current domain model has no entity or
/// fund cluster master data.
/// </summary>
public sealed class MonthlyRsmiReportRequest
{
    public int Year { get; init; }

    public int Month { get; init; }

    public string? EntityName { get; init; }

    public string? FundCluster { get; init; }
}
