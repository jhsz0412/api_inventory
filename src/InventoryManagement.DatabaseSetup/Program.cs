
using Approvals.Infrastructure;
using Approvals.Infrastructure.Persistence;
using BuildingBlocks.Application.Security;
using Delivery.Infrastructure;
using Delivery.Infrastructure.Persistence;
using Identity.Infrastructure;
using Identity.Infrastructure.Persistence;
using Inventory.Application.Services;
using Inventory.Infrastructure;
using Inventory.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Organization.Infrastructure;
using Organization.Infrastructure.Persistence;
using Planning.Infrastructure;
using Planning.Infrastructure.Persistence;
using Requisitions.Infrastructure;
using Requisitions.Infrastructure.Persistence;
using Navigation.Infrastructure;
using Navigation.Infrastructure.Persistence;
using Fulfillment.Infrastructure;
using Fulfillment.Infrastructure.Persistence;
using Notifications.Infrastructure;
using Notifications.Infrastructure.Persistence;

var apiProjectPath = Path.GetFullPath(
    Path.Combine(
        AppContext.BaseDirectory,
        "..", "..", "..", "..",
        "InventoryManagement.Api"));

var configuration = new ConfigurationBuilder()
    .SetBasePath(apiProjectPath)
    .AddJsonFile("appsettings.json", optional: false)
    .AddJsonFile("appsettings.Development.json", optional: true)
    .AddEnvironmentVariables()
    .Build();

var connectionString =
    configuration.GetConnectionString("InventoryManagement");

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Connection string 'InventoryManagement' was not found.");
}

var services = new ServiceCollection();

services.AddLogging(logging =>
    logging.AddConsole());

services.AddIdentityInfrastructure(configuration);
services.AddOrganizationInfrastructure(configuration);

// DatabaseSetup has no HTTP request. Opening-stock seeding calls the
// Inventory application service, which requires an access context, so this
// trusted seeding principal replaces the request-based provider in this host
// only. The API host keeps using the real request-based provider.
services.AddScoped<
    IAccessContextProvider,
    InventoryManagement.DatabaseSetup.Seeding.SeedingAccessContextProvider>();
services.AddPlanningInfrastructure(configuration);
services.AddRequisitionsInfrastructure(configuration);
services.AddInventoryInfrastructure(configuration);

services.AddScoped<
    Inventory.Application.Interfaces.IInventoryItemUsageLookup,
    InventoryManagement.DatabaseSetup.Seeding.NoRequisitionUsageLookup>();

services.AddDeliveryInfrastructure(configuration);
services.AddApprovalsInfrastructure(configuration);
services.AddNavigationInfrastructure(configuration);
services.AddFulfillmentInfrastructure(configuration);
services.AddNotificationsInfrastructure(configuration);

await using var serviceProvider = services.BuildServiceProvider();

await using var scope = serviceProvider.CreateAsyncScope();

// Migration order matters because some migrations add database-level
// foreign keys that span modules:
// - Identity and Requisitions both reference Organization.Employees.
// - Requisitions references Inventory.InventoryItems and
//   Inventory.StorageLocations.
// Therefore Organization runs first, and Inventory must run before
// Requisitions so those Inventory tables exist when Requisitions adds its
// cross-module foreign keys.
var contexts = new DbContext[]
{
    scope.ServiceProvider.GetRequiredService<OrganizationDbContext>(),
    scope.ServiceProvider.GetRequiredService<IdentityDbContext>(),
    scope.ServiceProvider.GetRequiredService<PlanningDbContext>(),
    scope.ServiceProvider.GetRequiredService<InventoryDbContext>(),
    scope.ServiceProvider.GetRequiredService<RequisitionsDbContext>(),
    scope.ServiceProvider.GetRequiredService<DeliveryDbContext>(),
    scope.ServiceProvider.GetRequiredService<ApprovalsDbContext>(),
    scope.ServiceProvider.GetRequiredService<NavigationDbContext>(),
    scope.ServiceProvider.GetRequiredService<FulfillmentDbContext>(),
    scope.ServiceProvider.GetRequiredService<NotificationsDbContext>()
};

Console.WriteLine("Inventory Management database migration");
Console.WriteLine($"Configuration directory: {apiProjectPath}");
Console.WriteLine(
    "Target database: " +
    new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connectionString).InitialCatalog);
Console.WriteLine();

foreach (var context in contexts)
{
    Console.WriteLine(
        $"Applying migrations: {context.GetType().Name}");

    await context.Database.MigrateAsync();

    Console.WriteLine("Completed.");
}

Console.WriteLine();
Console.WriteLine("All database migrations completed.");

// Seed default organization data
Console.WriteLine();
Console.WriteLine("Seeding default organization data...");

var organizationDb = scope.ServiceProvider
    .GetRequiredService<OrganizationDbContext>();

await InventoryManagement.DatabaseSetup.Seeding.OrganizationSeeder
    .SeedAsync(organizationDb);

// Seed default Identity data
Console.WriteLine("Default organization data seeded.");

Console.WriteLine();
Console.WriteLine("The System Administrator password is entered manually.");
Console.WriteLine("It is never generated, selected, or stored by this tool.");

var adminPassword = ReadPassword(
    "Enter the Administrator password (min 12 characters): ");

if (adminPassword.Length < 12)
{
    throw new InvalidOperationException(
        "The Administrator password must be at least 12 characters.");
}

var adminPasswordConfirmation = ReadPassword(
    "Confirm the Administrator password: ");

if (!string.Equals(
        adminPassword,
        adminPasswordConfirmation,
        StringComparison.Ordinal))
{
    throw new InvalidOperationException(
        "The Administrator password confirmation did not match.");
}

var identityDb = scope.ServiceProvider
    .GetRequiredService<IdentityDbContext>();

await InventoryManagement.DatabaseSetup.Seeding.IdentitySeeder
    .SeedAsync(
        identityDb,
        organizationDb,
        adminPassword);

Console.WriteLine("Default Identity data seeded.");

// Seed default Planning data
Console.WriteLine();
Console.WriteLine("Seeding default Planning data...");

var planningDb = scope.ServiceProvider
    .GetRequiredService<PlanningDbContext>();

await InventoryManagement.DatabaseSetup.Seeding.FiscalYearSeeder
    .SeedAsync(planningDb);

Console.WriteLine("Default Planning data seeded.");

// Seed default Inventory data
Console.WriteLine();
Console.WriteLine("Seeding default Inventory data...");

var inventoryDb = scope.ServiceProvider
    .GetRequiredService<InventoryDbContext>();

await InventoryManagement.DatabaseSetup.Seeding.InventorySeeder
    .SeedAsync(inventoryDb);

Console.WriteLine("Default Inventory data seeded.");

// Seed opening stock
Console.WriteLine();
Console.WriteLine("Seeding default opening stock...");

var inventoryService = scope.ServiceProvider
    .GetRequiredService<IInventoryService>();

await InventoryManagement.DatabaseSetup.Seeding.OpeningStockSeeder
    .SeedAsync(
        inventoryDb,
        inventoryService);

Console.WriteLine("Default opening stock seeding completed.");

// Seed default Navigation data
Console.WriteLine();
Console.WriteLine("Seeding default Navigation data...");

var navigationDb = scope.ServiceProvider
    .GetRequiredService<NavigationDbContext>();

await InventoryManagement.DatabaseSetup.Seeding.NavigationSeeder
    .SeedAsync(
        navigationDb,
        organizationDb);

Console.WriteLine("Default Navigation data seeded.");

// Reads a password from the console without echoing the characters.
// The value is used only in memory to create the Administrator account.
static string ReadPassword(string prompt)
{
    Console.Write(prompt);

    var password = new System.Text.StringBuilder();

    while (true)
    {
        var key = Console.ReadKey(intercept: true);

        if (key.Key == ConsoleKey.Enter)
        {
            Console.WriteLine();
            break;
        }

        if (key.Key == ConsoleKey.Backspace)
        {
            if (password.Length > 0)
            {
                password.Length--;
            }

            continue;
        }

        if (!char.IsControl(key.KeyChar))
        {
            password.Append(key.KeyChar);
        }
    }

    return password.ToString();
}

