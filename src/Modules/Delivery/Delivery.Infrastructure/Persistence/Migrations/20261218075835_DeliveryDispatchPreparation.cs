using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Delivery.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DeliveryDispatchPreparation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DeliveryItems_DeliveryId_InventoryItemId",
                table: "DeliveryItems");

            migrationBuilder.AddColumn<Guid>(
                name: "ClientRequestId",
                table: "Deliveries",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DispatchRemarks",
                table: "Deliveries",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PlannedDispatchDate",
                table: "Deliveries",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReadyForDispatchByEmployeeId",
                table: "Deliveries",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransportContact",
                table: "Deliveries",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransportMethod",
                table: "Deliveries",
                type: "nvarchar(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VehicleDetails",
                table: "Deliveries",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryItems_DeliveryId_InventoryItemId_StorageLocationId",
                table: "DeliveryItems",
                columns: new[] { "DeliveryId", "InventoryItemId", "StorageLocationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Deliveries_RequisitionId_ClientRequestId",
                table: "Deliveries",
                columns: new[] { "RequisitionId", "ClientRequestId" },
                unique: true,
                filter: "[ClientRequestId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DeliveryItems_DeliveryId_InventoryItemId_StorageLocationId",
                table: "DeliveryItems");

            migrationBuilder.DropIndex(
                name: "IX_Deliveries_RequisitionId_ClientRequestId",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "ClientRequestId",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "DispatchRemarks",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "PlannedDispatchDate",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "ReadyForDispatchByEmployeeId",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "TransportContact",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "TransportMethod",
                table: "Deliveries");

            migrationBuilder.DropColumn(
                name: "VehicleDetails",
                table: "Deliveries");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryItems_DeliveryId_InventoryItemId",
                table: "DeliveryItems",
                columns: new[] { "DeliveryId", "InventoryItemId" },
                unique: true);
        }
    }
}
