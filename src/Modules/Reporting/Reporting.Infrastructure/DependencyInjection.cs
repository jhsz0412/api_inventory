using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Reporting.Application.DTOs.Analytics;
using Reporting.Application.Interfaces;
using Reporting.Application.Services;
using Reporting.Infrastructure.Persistence.Repositories;

namespace Reporting.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddReportingInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var configuredMaxDays = configuration["Analytics:MaxRangeDays"];
        var maxRangeDays = int.TryParse(configuredMaxDays, out var parsedMaxDays) &&
            parsedMaxDays is > 0 and <= 3660
                ? parsedMaxDays
                : 730;

        services.AddSingleton(new AnalyticsOptions
        {
            MaxRangeDays = maxRangeDays
        });

        services.AddScoped<IReportingRepository, ReportingRepository>();
        services.AddScoped<IReportingService, ReportingService>();
        services.AddScoped<IAnalyticsRepository, AnalyticsRepository>();
        services.AddScoped<IAnalyticsService, AnalyticsService>();

        return services;
    }
}
