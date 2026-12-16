using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProcessingDepartment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsProcessingDepartment",
                schema: "Organization",
                table: "Departments",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "UX_Departments_ProcessingDepartment",
                schema: "Organization",
                table: "Departments",
                column: "IsProcessingDepartment",
                unique: true,
                filter: "[IsProcessingDepartment] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Departments_ProcessingDepartment",
                schema: "Organization",
                table: "Departments");

            migrationBuilder.DropColumn(
                name: "IsProcessingDepartment",
                schema: "Organization",
                table: "Departments");
        }
    }
}
