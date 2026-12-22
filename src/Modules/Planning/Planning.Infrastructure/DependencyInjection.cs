using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Planning.Application.Contracts;
using Planning.Application.Services.FiscalYears;
using Planning.Application.Services.Ppmps;
using Planning.Application.Services.Spreadsheets;
using Planning.Infrastructure.Persistence;
using Planning.Infrastructure.Repositories;
using Planning.Infrastructure.Spreadsheets;

namespace Planning.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPlanningInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration
            .GetConnectionString("InventoryManagement")
            ?? throw new InvalidOperationException(
                "Connection string 'InventoryManagement' was not found.");

        services.AddDbContext<PlanningDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddScoped<IFiscalYearRepository, FiscalYearRepository>();
        services.AddScoped<IPpmpRepository, PpmpRepository>();

        services.AddScoped<IFiscalYearService, FiscalYearService>();
        services.AddScoped<IPpmpService, PpmpService>();
        services.AddScoped<FiscalYearSpreadsheetService>();
        services.AddScoped<PpmpSpreadsheetService>();
        services.AddScoped<IPlanningWorkbook, ClosedXmlPlanningWorkbook>();
        services.AddScoped<IPlanningWorkbookTransaction, PlanningWorkbookTransaction>();
        services.AddScoped<
            Planning.Application.Search.IPpmpSearchQuery,
            PpmpSearchQuery>();

        return services;
    }
}
