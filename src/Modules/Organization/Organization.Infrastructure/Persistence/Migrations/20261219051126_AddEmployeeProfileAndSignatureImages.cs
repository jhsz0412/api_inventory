using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Organization.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEmployeeProfileAndSignatureImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ProfilePictureContentType",
                table: "Employees",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "ProfilePictureData",
                table: "Employees",
                type: "varbinary(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ProfilePictureUpdatedAtUtc",
                table: "Employees",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SignatureImageContentType",
                table: "Employees",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "SignatureImageData",
                table: "Employees",
                type: "varbinary(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SignatureImageUpdatedAtUtc",
                table: "Employees",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ProfilePictureContentType",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "ProfilePictureData",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "ProfilePictureUpdatedAtUtc",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "SignatureImageContentType",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "SignatureImageData",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "SignatureImageUpdatedAtUtc",
                table: "Employees");
        }
    }
}
