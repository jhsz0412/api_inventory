using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fulfillment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialFulfillment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "Fulfillment");

            migrationBuilder.CreateTable(
                name: "FulfillmentRecords",
                schema: "Fulfillment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequisitionNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    RequestingDepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProcessingDepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FinalApprovedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    AcceptedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AcceptedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    VerifiedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    VerifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReceivedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LastReceivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    HoldReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FulfillmentRecords", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FulfillmentEvents",
                schema: "Fulfillment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FulfillmentRecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RequisitionItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    InventoryItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PreviousQuantity = table.Column<decimal>(type: "decimal(18,4)", nullable: true),
                    NewQuantity = table.Column<decimal>(type: "decimal(18,4)", nullable: true),
                    ReferenceNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Remarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FulfillmentEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FulfillmentEvents_FulfillmentRecords_FulfillmentRecordId",
                        column: x => x.FulfillmentRecordId,
                        principalSchema: "Fulfillment",
                        principalTable: "FulfillmentRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FulfillmentItems",
                schema: "Fulfillment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FulfillmentRecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequisitionItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApprovedQuantity = table.Column<decimal>(type: "decimal(18,4)", nullable: false),
                    PreparedQuantity = table.Column<decimal>(type: "decimal(18,4)", nullable: false),
                    IssuedQuantity = table.Column<decimal>(type: "decimal(18,4)", nullable: false),
                    ReceivedQuantity = table.Column<decimal>(type: "decimal(18,4)", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StorageLocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FulfillmentItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FulfillmentItems_FulfillmentRecords_FulfillmentRecordId",
                        column: x => x.FulfillmentRecordId,
                        principalSchema: "Fulfillment",
                        principalTable: "FulfillmentRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FulfillmentEvents_FulfillmentRecordId_OccurredAtUtc",
                schema: "Fulfillment",
                table: "FulfillmentEvents",
                columns: new[] { "FulfillmentRecordId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_FulfillmentEvents_RequisitionId",
                schema: "Fulfillment",
                table: "FulfillmentEvents",
                column: "RequisitionId");

            migrationBuilder.CreateIndex(
                name: "IX_FulfillmentItems_InventoryItemId",
                schema: "Fulfillment",
                table: "FulfillmentItems",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "UX_FulfillmentItems_Record_RequisitionItem",
                schema: "Fulfillment",
                table: "FulfillmentItems",
                columns: new[] { "FulfillmentRecordId", "RequisitionItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FulfillmentRecords_FinalApprovedAtUtc",
                schema: "Fulfillment",
                table: "FulfillmentRecords",
                column: "FinalApprovedAtUtc");

            migrationBuilder.CreateIndex(
                name: "UX_FulfillmentRecords_RequisitionId",
                schema: "Fulfillment",
                table: "FulfillmentRecords",
                column: "RequisitionId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FulfillmentEvents",
                schema: "Fulfillment");

            migrationBuilder.DropTable(
                name: "FulfillmentItems",
                schema: "Fulfillment");

            migrationBuilder.DropTable(
                name: "FulfillmentRecords",
                schema: "Fulfillment");
        }
    }
}
