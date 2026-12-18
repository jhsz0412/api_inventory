using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fulfillment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DeliveryReceivingAndExceptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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
                name: "DeliveryReceipts",
                schema: "Fulfillment");
        }
    }
}
