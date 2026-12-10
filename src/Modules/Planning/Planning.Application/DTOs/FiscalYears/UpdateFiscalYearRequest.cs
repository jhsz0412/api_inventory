namespace Planning.Application.DTOs.FiscalYears;

public sealed record UpdateFiscalYearRequest(
    string? Code,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate);
