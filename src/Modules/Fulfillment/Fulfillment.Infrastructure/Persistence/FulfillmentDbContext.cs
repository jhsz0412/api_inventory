using Fulfillment.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fulfillment.Infrastructure.Persistence;

public sealed class FulfillmentDbContext(
    DbContextOptions<FulfillmentDbContext> options)
    : DbContext(options)
{
    public DbSet<FulfillmentRecord> FulfillmentRecords =>
        Set<FulfillmentRecord>();

    public DbSet<FulfillmentItem> FulfillmentItems =>
        Set<FulfillmentItem>();

    public DbSet<FulfillmentEvent> FulfillmentEvents =>
        Set<FulfillmentEvent>();

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        // Events are append-only and are added to an already tracked record.
        // Because the key is assigned in the domain, EF can discover a newly
        // appended event as Modified. Treat every modified event as new so it
        // is inserted instead of updated.
        foreach (var entry in ChangeTracker.Entries<FulfillmentEvent>())
        {
            if (entry.State == EntityState.Modified)
                entry.State = EntityState.Added;
        }

        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(FulfillmentDbContext).Assembly);
    }
}
