using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Approvals.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RequisitionApprovalClosure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RequisitionApprovals_RequisitionId",
                table: "RequisitionApprovals");

            migrationBuilder.AddColumn<bool>(
                name: "IsCancelled",
                table: "RequisitionApprovals",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionApprovals_RequisitionId",
                table: "RequisitionApprovals",
                column: "RequisitionId",
                unique: true,
                filter: "[IsCancelled] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionApprovals_RequisitionId_StartedAtUtc",
                table: "RequisitionApprovals",
                columns: new[] { "RequisitionId", "StartedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RequisitionApprovals_RequisitionId",
                table: "RequisitionApprovals");

            migrationBuilder.DropIndex(
                name: "IX_RequisitionApprovals_RequisitionId_StartedAtUtc",
                table: "RequisitionApprovals");

            migrationBuilder.DropColumn(
                name: "IsCancelled",
                table: "RequisitionApprovals");

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionApprovals_RequisitionId",
                table: "RequisitionApprovals",
                column: "RequisitionId",
                unique: true);
        }
    }
}
