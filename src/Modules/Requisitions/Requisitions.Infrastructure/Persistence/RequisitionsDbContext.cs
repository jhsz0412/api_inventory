using Microsoft.EntityFrameworkCore;
using Requisitions.Domain.Entities;

namespace Requisitions.Infrastructure.Persistence;

public sealed class RequisitionsDbContext : DbContext
{
    public RequisitionsDbContext(
        DbContextOptions<RequisitionsDbContext> options)
        : base(options)
    {
    }

    public DbSet<Requisition> Requisitions =>
        Set<Requisition>();

    public DbSet<RequisitionItem> RequisitionItems =>
        Set<RequisitionItem>();

    public DbSet<RequisitionNumberSequence> RequisitionNumberSequences =>
        Set<RequisitionNumberSequence>();

    public DbSet<RequisitionIssuance> RequisitionIssuances =>
        Set<RequisitionIssuance>();

    public DbSet<RequisitionIssuanceItem> RequisitionIssuanceItems =>
        Set<RequisitionIssuanceItem>();

    public DbSet<RequisitionIssuanceNumberSequence>
        RequisitionIssuanceNumberSequences =>
        Set<RequisitionIssuanceNumberSequence>();

    public DbSet<RequisitionIssuanceReturn> RequisitionIssuanceReturns =>
        Set<RequisitionIssuanceReturn>();

    public DbSet<RequisitionIssuanceReturnItem>
        RequisitionIssuanceReturnItems =>
        Set<RequisitionIssuanceReturnItem>();

    public DbSet<RequisitionIssuanceCorrection>
        RequisitionIssuanceCorrections =>
        Set<RequisitionIssuanceCorrection>();

    public DbSet<RequisitionIssuanceCorrectionItem>
        RequisitionIssuanceCorrectionItems =>
        Set<RequisitionIssuanceCorrectionItem>();

    public DbSet<RequisitionReturnNumberSequence>
        RequisitionReturnNumberSequences =>
        Set<RequisitionReturnNumberSequence>();

    public DbSet<RequisitionCorrectionNumberSequence>
        RequisitionCorrectionNumberSequences =>
        Set<RequisitionCorrectionNumberSequence>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(RequisitionsDbContext).Assembly);
    }
}