using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Approvals.Infrastructure.Persistence;
using Delivery.Infrastructure.Persistence;
using Fulfillment.Infrastructure.Persistence;
using Identity.Infrastructure.Persistence;
using Inventory.Infrastructure.Persistence;
using Navigation.Infrastructure.Persistence;
using Notifications.Infrastructure.Persistence;
using Organization.Infrastructure.Persistence;
using Planning.Infrastructure.Persistence;
using Requisitions.Infrastructure.Persistence;

namespace InventoryManagement.Api.Database;

public sealed class DatabaseMigrationService
{
    private const string MigrationLockResource = "InventoryManagement:DatabaseMigration";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<DatabaseMigrationService> _logger;

    public DatabaseMigrationService(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<DatabaseMigrationService> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        var autoMigrate = _configuration.GetValue<bool>("Database:AutoMigrate");

        if (!autoMigrate)
        {
            _logger.LogInformation(
                "Automatic database migration is disabled. Set Database:AutoMigrate to true to enable it.");

            return;
        }

        var connectionString = _configuration.GetConnectionString("InventoryManagement");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Connection string 'InventoryManagement' was not found.");
        }

        _logger.LogInformation(
            "Starting automatic database migration in {Environment}.",
            _environment.EnvironmentName);

        await using var lockConnection = new SqlConnection(connectionString);
        await lockConnection.OpenAsync(cancellationToken);

        await using var lockCommand = lockConnection.CreateCommand();
        lockCommand.CommandText = "sp_getapplock";
        lockCommand.CommandType = System.Data.CommandType.StoredProcedure;
        lockCommand.Parameters.AddWithValue("@Resource", MigrationLockResource);
        lockCommand.Parameters.AddWithValue("@LockMode", "Exclusive");
        lockCommand.Parameters.AddWithValue("@LockOwner", "Session");
        lockCommand.Parameters.AddWithValue("@LockTimeout", 300000);

        var lockResultValue = await lockCommand.ExecuteScalarAsync(cancellationToken);
        var lockResult = lockResultValue is int intValue
            ? intValue
            : Convert.ToInt32(lockResultValue);

        if (lockResult < 0)
        {
            throw new InvalidOperationException(
                $"Could not acquire the database migration lock (result {lockResult}).");
        }

        try
        {
            using var scope = _scopeFactory.CreateAsyncScope();
            var services = scope.ServiceProvider;

            // Migration order matters because some migrations add database-level
            // foreign keys that span modules. Keep this list aligned with
            // InventoryManagement.DatabaseSetup/Program.cs.
            var contexts = new DbContext[]
            {
                services.GetRequiredService<OrganizationDbContext>(),
                services.GetRequiredService<IdentityDbContext>(),
                services.GetRequiredService<PlanningDbContext>(),
                services.GetRequiredService<InventoryDbContext>(),
                services.GetRequiredService<RequisitionsDbContext>(),
                services.GetRequiredService<DeliveryDbContext>(),
                services.GetRequiredService<ApprovalsDbContext>(),
                services.GetRequiredService<NavigationDbContext>(),
                services.GetRequiredService<FulfillmentDbContext>(),
                services.GetRequiredService<NotificationsDbContext>()
            };

            foreach (var context in contexts)
            {
                var contextName = context.GetType().Name;

                _logger.LogInformation(
                    "Starting migration for {DbContext}.",
                    contextName);

                var pendingMigrations = (await context.Database
                    .GetPendingMigrationsAsync(cancellationToken))
                    .ToArray();

                if (pendingMigrations.Length == 0)
                {
                    _logger.LogInformation(
                        "No pending migrations for {DbContext}.",
                        contextName);
                }
                else
                {
                    _logger.LogInformation(
                        "Pending migrations for {DbContext}: {Migrations}.",
                        contextName,
                        string.Join(", ", pendingMigrations));
                }

                await context.Database.MigrateAsync(cancellationToken);

                _logger.LogInformation(
                    "Migration completed for {DbContext}.",
                    contextName);
            }

            _logger.LogInformation(
                "Automatic database migration completed successfully.");
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Automatic database migration failed.");

            throw;
        }
        finally
        {
            await using var releaseCommand = lockConnection.CreateCommand();
            releaseCommand.CommandText = "sp_releaseapplock";
            releaseCommand.CommandType = System.Data.CommandType.StoredProcedure;
            releaseCommand.Parameters.AddWithValue("@Resource", MigrationLockResource);
            releaseCommand.Parameters.AddWithValue("@LockOwner", "Session");

            await releaseCommand.ExecuteScalarAsync(cancellationToken);
        }
    }
}