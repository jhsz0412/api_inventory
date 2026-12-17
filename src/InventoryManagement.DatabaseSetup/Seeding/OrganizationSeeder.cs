using Microsoft.EntityFrameworkCore;
using Organization.Domain.Entities;
using Organization.Infrastructure.Persistence;

namespace InventoryManagement.DatabaseSetup.Seeding;

public static class OrganizationSeeder
{
    public static async Task SeedAsync(
        OrganizationDbContext db,
        CancellationToken cancellationToken = default)
    {
        // 1. Create or reuse the Administration department.
        var department = await db.Departments
            .SingleOrDefaultAsync(
                x => x.Code == "ADMIN",
                cancellationToken);

        if (department is null)
        {
            department = new Department(
                "ADMIN",
                "Administration");

            db.Departments.Add(department);
            await db.SaveChangesAsync(cancellationToken);
        }

        // 2. Create the Quezon City department catalogue.
        // Only missing codes are inserted, so the seeder stays idempotent and
        // never overwrites a department that was edited in the application.
        var existingDepartmentCodes = new HashSet<string>(
            await db.Departments
                .Select(x => x.Code)
                .ToListAsync(cancellationToken),
            StringComparer.OrdinalIgnoreCase);

        var newDepartments = new List<Department>();

        foreach (var (code, name) in DefaultDepartments)
        {
            // Add returns false when the code already exists, which also
            // guards against duplicates inside the catalogue itself.
            if (existingDepartmentCodes.Add(code))
            {
                newDepartments.Add(new Department(code, name));
            }
        }

        if (newDepartments.Count > 0)
        {
            db.Departments.AddRange(newDepartments);
            await db.SaveChangesAsync(cancellationToken);
        }

        Console.WriteLine(
            $"Department catalogue ready. Added: {newDepartments.Count}, " +
            $"Total: {DefaultDepartments.Length}.");

        // 3. Create or reuse the System Administrator position.
        var position = await db.Positions
            .SingleOrDefaultAsync(
                x => x.Code == "SYSADMIN",
                cancellationToken);

        if (position is null)
        {
            position = new Position(
                "SYSADMIN",
                "System Administrator");

            db.Positions.Add(position);
            await db.SaveChangesAsync(cancellationToken);
        }

        // 4. Create or reuse the System Administrator employee.
        var employee = await db.Employees
            .SingleOrDefaultAsync(
                x => x.EmployeeNumber == "ADMIN-001",
                cancellationToken);

        if (employee is null)
        {
            employee = new Employee(
                employeeNumber: "ADMIN-001",
                firstName: "System",
                lastName: "Administrator",
                departmentId: department.Id,
                positionId: position.Id,
                workEmail: "administrator@inventory.local");

            db.Employees.Add(employee);
            await db.SaveChangesAsync(cancellationToken);
        }

        // 5. Create or reuse the dedicated System Administrators group.
        var adminGroup = await db.Groups
            .SingleOrDefaultAsync(
                x => x.Code == "SYSADMIN",
                cancellationToken);

        if (adminGroup is null)
        {
            adminGroup = new Group(
                "SYSADMIN",
                "System Administrators");

            db.Groups.Add(adminGroup);
            await db.SaveChangesAsync(cancellationToken);
        }

        // 6. Ensure the System Administrator employee belongs
        //    to the dedicated System Administrators group.
        var adminMembership = await db.GroupMembers
            .SingleOrDefaultAsync(
                x => x.GroupId == adminGroup.Id
                    && x.EmployeeId == employee.Id,
                cancellationToken);

        if (adminMembership is null)
        {
            adminMembership = new GroupMember(
                adminGroup.Id,
                employee.Id);

            db.GroupMembers.Add(adminMembership);
            await db.SaveChangesAsync(cancellationToken);
        }

        Console.WriteLine(
            $"System Administrator ready. Employee: {employee.EmployeeNumber}, Group: {adminGroup.Code}");
    }

    // Quezon City department catalogue. Codes are unique, at most 30 characters,
    // and compared case-insensitively because that is how SQL Server compares the
    // unique index on Department.Code. Names are seeded exactly as supplied by the
    // city's department list.
    private static readonly (string Code, string Name)[] DefaultDepartments =
    [
        ("CPDD", "CITY PLANNING AND DEVELOPMENT DEPARTMENT"),
        ("QCU", "QUEZON CITY UNIVERSITY"),
        ("QCDRRM", "QC DISASTER RISK REDUCTION AND MANAGEMENT"),
        ("QMC", "QUEZON MEMORIAL CIRCLE"),
        ("QCPDAO", "QC PERSONS WITH DISABILITY AFFAIRS OFFICE"),
        ("QCFSTF", "QC FOOD SECURITY TASK FORCE"),
        ("QCGADCO", "QC GENDER AND DEVELOPMENT COUNCIL OFFICE"),
        ("POPS", "PEACE AND ORDER AND PUBLIC SAFETY (POPS)"),
        ("OCA", "OFFICE OF THE CITY ADMINISTRATOR"),
        ("CLD", "CITY LEGAL DEPARTMENT"),
        ("CCRD", "CITY CIVIL REGISTRY DEPARTMENT"),
        ("CBD", "CITY BUDGET DEPARTMENT"),
        ("CAD", "CITY ACCOUNTING DEPARTMENT"),
        ("DPOS", "DEPARTMENT OF PUBLIC ORDER AND SAFETY"),
        ("TTMD", "TRAFFIC TRANSPORT AND MANAGEMENT DEPARTMENT"),
        ("SSDD", "SOCIAL SERVICES DEVELOPMENT DEPARTMENT"),
        ("DSCWQC", "DEPARTMENT OF SANITATION AND CLEANUP WORKS OF QUEZON CITY"),
        ("CCESD", "CLIMATE CHANGE AND ENVIRONMENTAL SUSTAINABILITY DEPARTMENT"),
        ("PDAD", "PARKS DEVELOPMENT AND ADMINISTRATION DEPARTMENT"),
        ("MDAD", "MARKET DEVELOPMENT AND ADMINISTRATION DEPARTMENT"),
        ("OCASSESSOR", "OFFICE OF THE CITY ASSESSOR"),
        ("OCTREASURER", "OFFICE OF THE CITY TREASURER"),
        ("DOE", "DEPARTMENT OF ENGINEERING"),
        ("DBO", "DEPARTMENT OF THE BUILDING OFFICIAL"),
        ("QCHD", "QUEZON CITY HEALTH DEPARTMENT"),
        ("QCGH", "QUEZON CITY GENERAL HOSPITAL"),
        ("NDH", "NOVALICHES DISTRICT HOSPITAL"),
        ("RMBGH", "ROSARIO MACLANG BAUTISTA GENERAL HOSPITAL"),
        ("BPLD", "BUSINESS PERMITS AND LICENSING DEPARTMENT"),
        ("HRMD", "HUMAN RESOURCE MANAGEMENT DEPARTMENT"),
        ("QCSBCDPO", "QUEZON CITY SMALL BUSINESS COOPERATIVES DEVELOPMENT AND PROMOTION OFFICE"),
        ("QCPL", "QUEZON CITY PUBLIC LIBRARY"),
        ("BCRD", "BARANGAY AND COMMUNITY RELATIONS DEPARTMENT"),
        ("HCDRD", "HOUSING COMMUNITY DEVELOPMENT AND RESETTLEMENT DEPARTMENT"),
        ("ITDD", "INFORMATION TECHNOLOGY DEVELOPMENT DEPARTMENT"),
        ("PRD", "PROCUREMENT DEPARTMENT"),
        ("PESO", "PUBLIC EMPLOYMENT SERVICE OFFICE"),
        ("PAISD", "PUBLIC AFFAIRS AND INFORMATION SERVICE DEPARTMENT"),
        ("QCCSD", "QUEZON CITY CITIZEN'S SERVICES DEPARTMENT"),
        ("NDC", "NOVALICHES DISTRICT CENTER"),
        ("BAA", "BOARD OF ASSESSMENT APPEALS"),
        ("QCTD", "QUEZON CITY TOURISM DEPARTMENT"),
        ("CTYA", "CITY ARCHITECT DEPARTMENT"),
        ("CVD", "CITY VETERINARY DEPARTMENT"),
        ("LEIPO", "LOCAL ECONOMIC INVESTMENT PROMOTIONS OFFICE"),
        ("QCADAC", "QUEZON CITY ANTI-DRUG ABUSE COUNCIL (QCADAC)"),
        ("QCDTRC", "QUEZON CITY DRUG TREATMENT AND REHABILITATION CENTER (TAHANAN)"),
        ("QCCCD", "QUEZON CITY CENTER FOR CHILDREN WITH DISABILITIES"),
        ("QCYDO", "QUEZON CITY YOUTH DEVELOPMENT OFFICE"),
        ("QCPC", "QUEZON CITY PROTECTION CENTER"),
        ("QCCAC", "QUEZON CITY COMPETENCY ASSESSMENT CENTER"),
        ("QCPLEB", "QUEZON CITY PEOPLE'S LAW ENFORCEMENT BOARD"),
        ("QCPD", "QUEZON CITY POLICE DISTRICT"),
        ("QCFD", "QUEZON CITY FIRE DEPARTMENT"),
        ("QCJ", "QUEZON CITY JAIL"),
        ("NBI", "NATIONAL BUREAU OF INVESTIGATION"),
        ("QCPPO", "QUEZON CITY PAROLE AND PROBATION OFFICE"),
        ("COA", "COMMISSION ON AUDIT"),
        ("OCPS", "OFFICE OF THE CITY PROSECUTOR (DEPARTMENT OF JUSTICE)"),
        ("MTC", "METROPOLITAN TRIAL COURT (JUDICIARY)"),
        ("RTC", "REGIONAL TRIAL COURT (JUDICIARY)"),
        ("DCS", "DIVISION OF CITY SCHOOLS (DEPARTMENT OF EDUCATION)"),
        ("LMB", "LIGA NG MGA BARANGAY"),
        ("OSCA", "OFFICE OF THE SENIOR CITIZEN'S AFFAIRS"),
        ("TFCIS", "TASK FORCE CONTROL AND PREVENTION OF ILLEGAL STRUCTURES AND SQUATTING"),
        ("ASC", "AMORANTO SPORTS COMPLEX"),
        ("TFSL", "TASK FORCE STREETLIGHTS"),
        ("TFB", "TRICYCLE FRANCHISING BOARD"),
        ("OSSC", "OFFICE OF THE SECRETARY TO THE SANGGUNIANG PANLUNGSOD"),
        ("CGSD", "CITY GENERAL SERVICES DEPARTMENT")
    ];
}
