using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Requisitions.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRisDocumentStructure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ReceivedByEmployeeId",
                table: "Requisitions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Requisitions_ReceivedByEmployeeId",
                table: "Requisitions",
                column: "ReceivedByEmployeeId");

            // The designated receiver points at the Organization module's
            // Employees table. EF Core cannot model a relationship that spans
            // two DbContexts, so the database-level foreign key is added here to
            // preserve referential integrity. ON DELETE NO ACTION keeps
            // historical requisitions from being cascaded away.
            migrationBuilder.Sql(
                "IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys " +
                "WHERE name = N'FK_Requisitions_Employees_ReceivedByEmployeeId') " +
                "ALTER TABLE [Requisitions] ADD CONSTRAINT " +
                "[FK_Requisitions_Employees_ReceivedByEmployeeId] FOREIGN KEY " +
                "([ReceivedByEmployeeId]) REFERENCES [Employees] ([Id]) " +
                "ON DELETE NO ACTION;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM sys.foreign_keys " +
                "WHERE name = N'FK_Requisitions_Employees_ReceivedByEmployeeId') " +
                "ALTER TABLE [Requisitions] DROP CONSTRAINT " +
                "[FK_Requisitions_Employees_ReceivedByEmployeeId];");

            migrationBuilder.DropIndex(
                name: "IX_Requisitions_ReceivedByEmployeeId",
                table: "Requisitions");

            migrationBuilder.DropColumn(
                name: "ReceivedByEmployeeId",
                table: "Requisitions");
        }
    }
}
