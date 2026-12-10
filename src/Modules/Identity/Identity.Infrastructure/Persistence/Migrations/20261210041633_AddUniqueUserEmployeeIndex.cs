using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Identity.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueUserEmployeeIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_EmployeeId",
                table: "Users");

            migrationBuilder.CreateIndex(
                name: "IX_Users_EmployeeId",
                table: "Users",
                column: "EmployeeId",
                unique: true);

            // Users.EmployeeId points at the Organization module's Employees
            // table. EF Core cannot model a relationship that spans two
            // DbContexts, so the database-level foreign key is added here to
            // preserve referential integrity. ON DELETE NO ACTION keeps
            // historical accounts from being cascaded away.
            migrationBuilder.Sql(
                "IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys " +
                "WHERE name = N'FK_Users_Employees_EmployeeId') " +
                "ALTER TABLE [Users] ADD CONSTRAINT " +
                "[FK_Users_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) " +
                "REFERENCES [Employees] ([Id]) ON DELETE NO ACTION;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM sys.foreign_keys " +
                "WHERE name = N'FK_Users_Employees_EmployeeId') " +
                "ALTER TABLE [Users] DROP CONSTRAINT " +
                "[FK_Users_Employees_EmployeeId];");

            migrationBuilder.DropIndex(
                name: "IX_Users_EmployeeId",
                table: "Users");

            migrationBuilder.CreateIndex(
                name: "IX_Users_EmployeeId",
                table: "Users",
                column: "EmployeeId");
        }
    }
}
