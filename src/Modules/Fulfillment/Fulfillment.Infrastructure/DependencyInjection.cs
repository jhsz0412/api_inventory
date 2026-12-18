using Fulfillment.Application.Interfaces;
using Fulfillment.Application.Services;
using Fulfillment.Infrastructure.Persistence;
using Fulfillment.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Fulfillment.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddFulfillmentInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration
            .GetConnectionString("InventoryManagement")
            ?? throw new InvalidOperationException(
                "Connection string 'InventoryManagement' was not found.");

        services.AddDbContext<FulfillmentDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddScoped<IFulfillmentRepository, FulfillmentRepository>();
        services.AddScoped<IFulfillmentService, FulfillmentService>();
        services.AddScoped<IReceivingRepository, ReceivingRepository>();
        services.AddScoped<FulfillmentReceivingService>();

        return services;
    }
}
