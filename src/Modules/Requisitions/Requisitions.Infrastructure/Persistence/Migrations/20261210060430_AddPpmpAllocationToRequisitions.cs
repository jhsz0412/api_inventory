using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Requisitions.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPpmpAllocationToRequisitions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "QuantityRequested",
                table: "RequisitionItems",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<decimal>(
                name: "EstimatedUnitCost",
                table: "RequisitionItems",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "FulfilledQuantity",
                table: "RequisitionItems",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "PPMPItemId",
                table: "RequisitionItems",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionItems_PPMPItemId",
                table: "RequisitionItems",
                column: "PPMPItemId");

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionItems_RequisitionId_PPMPItemId",
                table: "RequisitionItems",
                columns: new[] { "RequisitionId", "PPMPItemId" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_RequisitionItems_EstimatedUnitCost",
                table: "RequisitionItems",
                sql: "[EstimatedUnitCost] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RequisitionItems_FulfilledQuantity",
                table: "RequisitionItems",
                sql: "[FulfilledQuantity] >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RequisitionItems_PPMPItemId",
                table: "RequisitionItems");

            migrationBuilder.DropIndex(
                name: "IX_RequisitionItems_RequisitionId_PPMPItemId",
                table: "RequisitionItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RequisitionItems_EstimatedUnitCost",
                table: "RequisitionItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RequisitionItems_FulfilledQuantity",
                table: "RequisitionItems");

            migrationBuilder.DropColumn(
                name: "EstimatedUnitCost",
                table: "RequisitionItems");

            migrationBuilder.DropColumn(
                name: "FulfilledQuantity",
                table: "RequisitionItems");

            migrationBuilder.DropColumn(
                name: "PPMPItemId",
                table: "RequisitionItems");

            migrationBuilder.AlterColumn<int>(
                name: "QuantityRequested",
                table: "RequisitionItems",
                type: "int",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)",
                oldPrecision: 18,
                oldScale: 4);
        }
    }
}
