using Microsoft.EntityFrameworkCore;
using Planning.Domain.Entities;

namespace Planning.Infrastructure.Persistence;

public sealed class PlanningDbContext(
    DbContextOptions<PlanningDbContext> options)
    : DbContext(options)
{
    public DbSet<FiscalYear> FiscalYears => Set<FiscalYear>();

    public DbSet<Ppmp> Ppmps => Set<Ppmp>();

    public DbSet<PpmpItem> PpmpItems => Set<PpmpItem>();

    public DbSet<PpmpApprovalHistory> PpmpApprovalHistories =>
        Set<PpmpApprovalHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(PlanningDbContext).Assembly);
    }
}
