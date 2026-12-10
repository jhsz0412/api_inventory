using Planning.Application.Contracts;
using Planning.Application.DTOs.FiscalYears;
using Planning.Domain.Entities;

namespace Planning.Application.Services.FiscalYears;

public sealed class FiscalYearService(
    IFiscalYearRepository repository) : IFiscalYearService
{
    public async Task<IReadOnlyList<FiscalYearResponse>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var fiscalYears = await repository.GetAllAsync(cancellationToken);
        return fiscalYears.Select(MapToResponse).ToList();
    }

    public async Task<FiscalYearResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var fiscalYear = await repository.GetByIdAsync(id, cancellationToken);
        return fiscalYear is null ? null : MapToResponse(fiscalYear);
    }

    public async Task<FiscalYearResponse> CreateAsync(
        CreateFiscalYearRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        ValidateDateRange(request.StartDate, request.EndDate);

        var code = NormalizeCode(request);

        if (await repository.ExistsByCodeAsync(
                code, cancellationToken: cancellationToken))
        {
            throw new InvalidOperationException(
                $"A fiscal year with code '{code}' already exists.");
        }

        if (await repository.ExistsByNameAsync(
                request.Name, cancellationToken: cancellationToken))
        {
            throw new InvalidOperationException(
                $"A fiscal year named '{request.Name.Trim()}' already exists.");
        }

        if (await repository.HasOverlapAsync(
                request.StartDate,
                request.EndDate,
                cancellationToken: cancellationToken))
        {
            throw new InvalidOperationException(
                "The date range overlaps with an existing fiscal year.");
        }

        var fiscalYear = new FiscalYear(
            code, request.Name, request.StartDate, request.EndDate);

        await repository.AddAsync(fiscalYear, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);

        return MapToResponse(fiscalYear);
    }

    public async Task<FiscalYearResponse?> UpdateAsync(
        Guid id,
        UpdateFiscalYearRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        ValidateDateRange(request.StartDate, request.EndDate);

        var fiscalYear = await repository.GetByIdAsync(id, cancellationToken);
        if (fiscalYear is null)
            return null;

        var code = NormalizeCode(request);

        if (await repository.ExistsByCodeAsync(
                code, excludeId: id,
                cancellationToken: cancellationToken))
        {
            throw new InvalidOperationException(
                $"A fiscal year with code '{code}' already exists.");
        }

        if (await repository.ExistsByNameAsync(
                request.Name, excludeId: id,
                cancellationToken: cancellationToken))
        {
            throw new InvalidOperationException(
                $"A fiscal year named '{request.Name.Trim()}' already exists.");
        }

        if (await repository.HasOverlapAsync(
                request.StartDate, request.EndDate,
                excludeId: id, cancellationToken: cancellationToken))
        {
            throw new InvalidOperationException(
                "The date range overlaps with another fiscal year.");
        }

        fiscalYear.UpdateDetails(
            code, request.Name, request.StartDate, request.EndDate);

        await repository.SaveChangesAsync(cancellationToken);
        return MapToResponse(fiscalYear);
    }

    public async Task<bool> ActivateAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var fiscalYear = await repository.GetByIdAsync(id, cancellationToken);
        if (fiscalYear is null)
            return false;

        fiscalYear.Open();
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeactivateAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var fiscalYear = await repository.GetByIdAsync(id, cancellationToken);
        if (fiscalYear is null)
            return false;

        fiscalYear.Close();
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var fiscalYear = await repository.GetByIdAsync(id, cancellationToken);
        if (fiscalYear is null)
            return false;

        if (await repository.HasPpmpsAsync(id, cancellationToken))
            throw new InvalidOperationException(
                "This fiscal year cannot be deleted because PPMP records " +
                "already reference it.");

        repository.Remove(fiscalYear);
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static string NormalizeCode(CreateFiscalYearRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.Code))
            return request.Code.Trim().ToUpperInvariant();

        return $"FY-{request.StartDate.Year}";
    }

    private static string NormalizeCode(UpdateFiscalYearRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.Code))
            return request.Code.Trim().ToUpperInvariant();

        return $"FY-{request.StartDate.Year}";
    }

    private static void ValidateDateRange(
        DateOnly startDate, DateOnly endDate)
    {
        if (endDate <= startDate)
            throw new ArgumentException(
                "Fiscal year end date must be later than its start date.");
    }

    private static FiscalYearResponse MapToResponse(FiscalYear fiscalYear)
    {
        return new FiscalYearResponse(
            fiscalYear.Id,
            fiscalYear.Name,
            fiscalYear.StartDate,
            fiscalYear.EndDate,
            fiscalYear.IsActive,
            fiscalYear.CreatedAtUtc,
            fiscalYear.Code,
            fiscalYear.Status.ToString(),
            fiscalYear.UpdatedAtUtc);
    }
}
