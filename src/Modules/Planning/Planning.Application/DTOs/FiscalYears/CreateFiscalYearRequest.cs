namespace Planning.Application.DTOs.FiscalYears;

public sealed record CreateFiscalYearRequest(
    string? Code,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate);
