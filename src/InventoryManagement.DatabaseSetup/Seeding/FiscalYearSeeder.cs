using Microsoft.EntityFrameworkCore;
using Planning.Domain.Entities;
using Planning.Infrastructure.Persistence;

namespace InventoryManagement.DatabaseSetup.Seeding;

public static class FiscalYearSeeder
{
    private const int FirstYear = 2026;
    private const int LastYear = 2030;

    public static async Task SeedAsync(
        PlanningDbContext planningDb,
        CancellationToken cancellationToken = default)
    {
        for (var year = FirstYear; year <= LastYear; year++)
        {
            var name = $"FY {year}";
            var startDate = new DateOnly(year, 1, 1);
            var endDate = new DateOnly(year, 12, 31);

            var existing = await planningDb.FiscalYears
                .SingleOrDefaultAsync(
                    x => x.Name == name,
                    cancellationToken);

            if (existing is not null)
            {
                if (existing.StartDate != startDate ||
                    existing.EndDate != endDate)
                {
                    throw new InvalidOperationException(
                        $"Fiscal year '{name}' already exists " +
                        "with different dates. No changes were made.");
                }

                Console.WriteLine(
                    $"Fiscal year already exists: {name}");

                continue;
            }

            var overlaps = await planningDb.FiscalYears
                .AnyAsync(
                    x => x.StartDate <= endDate &&
                         x.EndDate >= startDate,
                    cancellationToken);

            if (overlaps)
            {
                throw new InvalidOperationException(
                    $"Another fiscal year overlaps with {name}. " +
                    "Resolve the conflicting dates before seeding.");
            }

            var fiscalYear = new FiscalYear(
                name,
                startDate,
                endDate);

            planningDb.FiscalYears.Add(fiscalYear);

            await planningDb.SaveChangesAsync(cancellationToken);

            Console.WriteLine(
                $"Fiscal year seeded: {name} " +
                $"({startDate:yyyy-MM-dd} to {endDate:yyyy-MM-dd})");
        }
    }
}
