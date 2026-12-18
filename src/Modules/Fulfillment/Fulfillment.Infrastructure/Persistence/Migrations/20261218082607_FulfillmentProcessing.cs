using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fulfillment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FulfillmentProcessing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AllocatedQuantity",
                schema: "Fulfillment",
                table: "FulfillmentItems",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PackedQuantity",
                schema: "Fulfillment",
                table: "FulfillmentItems",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m);

            // The snapshot predates allocation and packing. Preserve already
            // prepared and issued quantities without inventing package records.
            migrationBuilder.Sql("""
                UPDATE [Fulfillment].[FulfillmentItems]
                SET [AllocatedQuantity] = [PreparedQuantity],
                    [PackedQuantity] = [IssuedQuantity]
                WHERE [PreparedQuantity] > 0 OR [IssuedQuantity] > 0;
                """);

            migrationBuilder.CreateTable(
                name: "FulfillmentPackages",
                schema: "Fulfillment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FulfillmentRecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PackageNumber = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    PackedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PackedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FulfillmentPackages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FulfillmentPackages_FulfillmentRecords_FulfillmentRecordId",
                        column: x => x.FulfillmentRecordId,
                        principalSchema: "Fulfillment",
                        principalTable: "FulfillmentRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FulfillmentPickingRecords",
                schema: "Fulfillment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FulfillmentRecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequisitionItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StorageLocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuantityPicked = table.Column<decimal>(type: "decimal(18,4)", nullable: false),
                    PickedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PickedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FulfillmentPickingRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FulfillmentPickingRecords_FulfillmentRecords_FulfillmentRecordId",
                        column: x => x.FulfillmentRecordId,
                        principalSchema: "Fulfillment",
                        principalTable: "FulfillmentRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FulfillmentPackageItems",
                schema: "Fulfillment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FulfillmentPackageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequisitionItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuantityPacked = table.Column<decimal>(type: "decimal(18,4)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FulfillmentPackageItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FulfillmentPackageItems_FulfillmentPackages_FulfillmentPackageId",
                        column: x => x.FulfillmentPackageId,
                        principalSchema: "Fulfillment",
                        principalTable: "FulfillmentPackages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "UX_FulfillmentPackageItems_Package_RequisitionItem",
                schema: "Fulfillment",
                table: "FulfillmentPackageItems",
                columns: new[] { "FulfillmentPackageId", "RequisitionItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_FulfillmentPackages_Record_RequestId",
                schema: "Fulfillment",
                table: "FulfillmentPackages",
                columns: new[] { "FulfillmentRecordId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FulfillmentPickingRecords_FulfillmentRecordId_PickedAtUtc",
                schema: "Fulfillment",
                table: "FulfillmentPickingRecords",
                columns: new[] { "FulfillmentRecordId", "PickedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_FulfillmentPickingRecords_RequisitionItemId",
                schema: "Fulfillment",
                table: "FulfillmentPickingRecords",
                column: "RequisitionItemId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FulfillmentPackageItems",
                schema: "Fulfillment");

            migrationBuilder.DropTable(
                name: "FulfillmentPickingRecords",
                schema: "Fulfillment");

            migrationBuilder.DropTable(
                name: "FulfillmentPackages",
                schema: "Fulfillment");

            migrationBuilder.DropColumn(
                name: "AllocatedQuantity",
                schema: "Fulfillment",
                table: "FulfillmentItems");

            migrationBuilder.DropColumn(
                name: "PackedQuantity",
                schema: "Fulfillment",
                table: "FulfillmentItems");
        }
    }
}
