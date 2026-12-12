using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Requisitions.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SupportPartialRequisitionIssuance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_RequisitionIssuances_RequisitionId_Issued",
                table: "RequisitionIssuances");

            migrationBuilder.AddColumn<Guid>(
                name: "ClientRequestId",
                table: "RequisitionIssuances",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_RequisitionIssuances_RequisitionId_ClientRequestId",
                table: "RequisitionIssuances",
                columns: new[] { "RequisitionId", "ClientRequestId" },
                unique: true,
                filter: "[ClientRequestId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_RequisitionIssuances_RequisitionId_ClientRequestId",
                table: "RequisitionIssuances");

            migrationBuilder.DropColumn(
                name: "ClientRequestId",
                table: "RequisitionIssuances");

            migrationBuilder.CreateIndex(
                name: "UX_RequisitionIssuances_RequisitionId_Issued",
                table: "RequisitionIssuances",
                column: "RequisitionId",
                unique: true,
                filter: "[Status] = 'Issued'");
        }
    }
}
