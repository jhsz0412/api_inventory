using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Approvals.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPpmpApprovalSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DepartmentApprovalWorkflows_DepartmentId_Active",
                table: "DepartmentApprovalWorkflows");

            migrationBuilder.DropIndex(
                name: "IX_DepartmentApprovalWorkflows_DepartmentId_Name",
                table: "DepartmentApprovalWorkflows");

            migrationBuilder.AddColumn<int>(
                name: "ApprovalType",
                table: "DepartmentApprovalWorkflows",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "ApprovalType",
                table: "ApprovalAuditLogs",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<Guid>(
                name: "PpmpApprovalId",
                table: "ApprovalAuditLogs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PpmpId",
                table: "ApprovalAuditLogs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PpmpApprovals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PpmpId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsCompleted = table.Column<bool>(type: "bit", nullable: false),
                    IsRejected = table.Column<bool>(type: "bit", nullable: false),
                    IsCancelled = table.Column<bool>(type: "bit", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PpmpApprovals", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PpmpApprovalSteps",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PpmpApprovalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApproverEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SequenceOrder = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ActedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Comments = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PpmpApprovalSteps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PpmpApprovalSteps_PpmpApprovals_PpmpApprovalId",
                        column: x => x.PpmpApprovalId,
                        principalTable: "PpmpApprovals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentApprovalWorkflows_DepartmentId_ApprovalType_Name",
                table: "DepartmentApprovalWorkflows",
                columns: new[] { "DepartmentId", "ApprovalType", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentApprovalWorkflows_DepartmentId_Type_Active",
                table: "DepartmentApprovalWorkflows",
                columns: new[] { "DepartmentId", "ApprovalType" },
                unique: true,
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalAuditLogs_PpmpId_OccurredAtUtc",
                table: "ApprovalAuditLogs",
                columns: new[] { "PpmpId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PpmpApprovals_PpmpId_Open",
                table: "PpmpApprovals",
                column: "PpmpId",
                unique: true,
                filter: "[IsCompleted] = 0 AND [IsRejected] = 0 AND [IsCancelled] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_PpmpApprovalSteps_PpmpApprovalId_SequenceOrder",
                table: "PpmpApprovalSteps",
                columns: new[] { "PpmpApprovalId", "SequenceOrder" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PpmpApprovalSteps");

            migrationBuilder.DropTable(
                name: "PpmpApprovals");

            migrationBuilder.DropIndex(
                name: "IX_DepartmentApprovalWorkflows_DepartmentId_ApprovalType_Name",
                table: "DepartmentApprovalWorkflows");

            migrationBuilder.DropIndex(
                name: "IX_DepartmentApprovalWorkflows_DepartmentId_Type_Active",
                table: "DepartmentApprovalWorkflows");

            migrationBuilder.DropIndex(
                name: "IX_ApprovalAuditLogs_PpmpId_OccurredAtUtc",
                table: "ApprovalAuditLogs");

            migrationBuilder.DropColumn(
                name: "ApprovalType",
                table: "DepartmentApprovalWorkflows");

            migrationBuilder.DropColumn(
                name: "ApprovalType",
                table: "ApprovalAuditLogs");

            migrationBuilder.DropColumn(
                name: "PpmpApprovalId",
                table: "ApprovalAuditLogs");

            migrationBuilder.DropColumn(
                name: "PpmpId",
                table: "ApprovalAuditLogs");

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentApprovalWorkflows_DepartmentId_Active",
                table: "DepartmentApprovalWorkflows",
                column: "DepartmentId",
                unique: true,
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentApprovalWorkflows_DepartmentId_Name",
                table: "DepartmentApprovalWorkflows",
                columns: new[] { "DepartmentId", "Name" },
                unique: true);
        }
    }
}
