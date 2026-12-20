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
                name: "DeliveryReceipts",
                schema: "Fulfillment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeliveryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IssuanceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReceivedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReceiverDepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReceiverName = table.Column<string>(type: "nvarchar(302)", maxLength: 302, nullable: false),
                    ReceiverDepartment = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    PreviousStatus = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    NewStatus = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryReceipts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DeliveryReceivingExceptions",
                schema: "Fulfillment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeliveryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeliveryItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    ExpectedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    ReceivedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    DiscrepancyQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    RecordedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ReviewRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolutionRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ResolvedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ResolvedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ResolutionRemarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ActionTaken = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RelatedReturnId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryReceivingExceptions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DeliveryReceivingReturns",
                schema: "Fulfillment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeliveryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeliveryItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IssuanceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuantityReturned = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ProcessedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReturnedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    StorageLocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StorageLocationLabel = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                    WarehouseReturnId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    WarehouseReturnNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryReceivingReturns", x => x.Id);
                });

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
                name: "DeliveryReceiptLines",
                schema: "Fulfillment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeliveryReceiptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeliveryItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IssuanceItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequisitionItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuantityReceived = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryReceiptLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DeliveryReceiptLines_DeliveryReceipts_DeliveryReceiptId",
                        column: x => x.DeliveryReceiptId,
                        principalSchema: "Fulfillment",
                        principalTable: "DeliveryReceipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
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
                    AllocatedQuantity = table.Column<decimal>(type: "decimal(18,4)", nullable: false),
                    PreparedQuantity = table.Column<decimal>(type: "decimal(18,4)", nullable: false),
                    PackedQuantity = table.Column<decimal>(type: "decimal(18,4)", nullable: false),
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
                name: "IX_DeliveryReceiptLines_DeliveryReceiptId",
                schema: "Fulfillment",
                table: "DeliveryReceiptLines",
                column: "DeliveryReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryReceipts_DeliveryId_RequestId",
                schema: "Fulfillment",
                table: "DeliveryReceipts",
                columns: new[] { "DeliveryId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryReceipts_RequisitionId",
                schema: "Fulfillment",
                table: "DeliveryReceipts",
                column: "RequisitionId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryReceivingExceptions_DeliveryId_RequestId",
                schema: "Fulfillment",
                table: "DeliveryReceivingExceptions",
                columns: new[] { "DeliveryId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryReceivingExceptions_RequisitionId",
                schema: "Fulfillment",
                table: "DeliveryReceivingExceptions",
                column: "RequisitionId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryReceivingReturns_DeliveryId_RequestId",
                schema: "Fulfillment",
                table: "DeliveryReceivingReturns",
                columns: new[] { "DeliveryId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryReceivingReturns_RequisitionId",
                schema: "Fulfillment",
                table: "DeliveryReceivingReturns",
                column: "RequisitionId");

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
                name: "DeliveryReceiptLines",
                schema: "Fulfillment");

            migrationBuilder.DropTable(
                name: "DeliveryReceivingExceptions",
                schema: "Fulfillment");

            migrationBuilder.DropTable(
                name: "DeliveryReceivingReturns",
                schema: "Fulfillment");

            migrationBuilder.DropTable(
                name: "FulfillmentEvents",
                schema: "Fulfillment");

            migrationBuilder.DropTable(
                name: "FulfillmentItems",
                schema: "Fulfillment");

            migrationBuilder.DropTable(
                name: "FulfillmentPackageItems",
                schema: "Fulfillment");

            migrationBuilder.DropTable(
                name: "FulfillmentPickingRecords",
                schema: "Fulfillment");

            migrationBuilder.DropTable(
                name: "DeliveryReceipts",
                schema: "Fulfillment");

            migrationBuilder.DropTable(
                name: "FulfillmentPackages",
                schema: "Fulfillment");

            migrationBuilder.DropTable(
                name: "FulfillmentRecords",
                schema: "Fulfillment");
        }
    }
}
