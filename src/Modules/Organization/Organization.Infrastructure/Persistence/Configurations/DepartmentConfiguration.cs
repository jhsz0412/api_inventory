using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Organization.Domain.Entities;

namespace Organization.Infrastructure.Persistence.Configurations;

public sealed class DepartmentConfiguration
    : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> entity)
    {
        entity.ToTable("Departments", "Organization");

        entity.HasKey(department => department.Id);

        entity.Property(department => department.Code)
            .HasMaxLength(30)
            .IsRequired();

        entity.Property(department => department.Name)
            .HasMaxLength(150)
            .IsRequired();

        entity.Property(department => department.IsActive)
            .IsRequired();

        entity.Property(department => department.CreatedAtUtc)
            .IsRequired();

        entity.HasIndex(department => department.Code)
            .IsUnique();

        // A department is the centralized processing department while this is
        // true. The filtered unique index guarantees at most one designated
        // department at the database level.
        entity.Property(department => department.IsProcessingDepartment)
            .HasDefaultValue(false)
            .IsRequired();

        entity.HasIndex(department => department.IsProcessingDepartment)
            .IsUnique()
            .HasFilter("[IsProcessingDepartment] = 1")
            .HasDatabaseName("UX_Departments_ProcessingDepartment");
    }
}