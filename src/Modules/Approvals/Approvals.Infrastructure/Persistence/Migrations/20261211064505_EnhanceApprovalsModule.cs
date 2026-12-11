using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Approvals.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnhanceApprovalsModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DepartmentApprovalWorkflows_DepartmentId_IsActive",
                table: "DepartmentApprovalWorkflows");

            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentApprovalWorkflowId",
                table: "ApprovalAuditLogs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionApprovalSteps_ApproverEmployeeId_Status",
                table: "RequisitionApprovalSteps",
                columns: new[] { "ApproverEmployeeId", "Status" });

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

            migrationBuilder.CreateIndex(
                name: "IX_ApprovalAuditLogs_DepartmentApprovalWorkflowId_OccurredAtUtc",
                table: "ApprovalAuditLogs",
                columns: new[] { "DepartmentApprovalWorkflowId", "OccurredAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RequisitionApprovalSteps_ApproverEmployeeId_Status",
                table: "RequisitionApprovalSteps");

            migrationBuilder.DropIndex(
                name: "IX_DepartmentApprovalWorkflows_DepartmentId_Active",
                table: "DepartmentApprovalWorkflows");

            migrationBuilder.DropIndex(
                name: "IX_DepartmentApprovalWorkflows_DepartmentId_Name",
                table: "DepartmentApprovalWorkflows");

            migrationBuilder.DropIndex(
                name: "IX_ApprovalAuditLogs_DepartmentApprovalWorkflowId_OccurredAtUtc",
                table: "ApprovalAuditLogs");

            migrationBuilder.DropColumn(
                name: "DepartmentApprovalWorkflowId",
                table: "ApprovalAuditLogs");

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentApprovalWorkflows_DepartmentId_IsActive",
                table: "DepartmentApprovalWorkflows",
                columns: new[] { "DepartmentId", "IsActive" });
        }
    }
}
