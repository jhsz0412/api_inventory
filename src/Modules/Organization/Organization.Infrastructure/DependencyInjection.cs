using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Organization.Application.Contracts;
using Organization.Application.Services.Departments;
using Organization.Application.Services.Directory;
using Organization.Application.Services.Employees;
using Organization.Application.Services.GroupMembers;
using Organization.Application.Services.Groups;
using Organization.Application.Services.Positions;
using Organization.Infrastructure.Persistence;
using Organization.Infrastructure.Repositories;
using Organization.Infrastructure.Spreadsheets;

namespace Organization.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddOrganizationInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration
            .GetConnectionString("InventoryManagement")
            ?? throw new InvalidOperationException(
                "Connection string 'InventoryManagement' was not found.");

        services.AddDbContext<OrganizationDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddScoped<IDepartmentRepository, DepartmentRepository>();
        services.AddScoped<IDepartmentService, DepartmentService>();

        services.AddScoped<IGroupRepository, GroupRepository>();
        services.AddScoped<IGroupService, GroupService>();

        services.AddScoped<IPositionRepository, PositionRepository>();
        services.AddScoped<IPositionService, PositionService>();
        services.AddScoped(typeof(IDirectorySpreadsheetRepository<>), typeof(DirectorySpreadsheetRepository<>));
        services.AddScoped(typeof(DirectorySpreadsheetService<>));
        services.AddScoped<IDirectorySpreadsheetCodec, ClosedXmlDirectorySpreadsheetCodec>();
        services.AddScoped<IEmployeeRepository, EmployeeRepository>();
        services.AddScoped<IEmployeeService, EmployeeService>();
        services.AddScoped<
            IEmployeeSpreadsheetCodec,
            ClosedXmlEmployeeSpreadsheetCodec>();
        services.AddScoped<
            IEmployeeImportExportService,
            EmployeeImportExportService>();
        services.AddScoped<IGroupMemberRepository, GroupMemberRepository>();
        services.AddScoped<IGroupMemberService, GroupMemberService>();
        services.AddScoped<
            Organization.Application.Search.IEmployeeSearchQuery,
            EmployeeSearchQuery>();
        services.AddScoped<
            Organization.Application.Search.IDepartmentSearchQuery,
            DepartmentSearchQuery>();



        return services;
    }
}
