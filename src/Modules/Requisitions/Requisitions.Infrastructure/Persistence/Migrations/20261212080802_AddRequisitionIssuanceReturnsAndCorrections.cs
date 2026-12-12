using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Requisitions.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRequisitionIssuanceReturnsAndCorrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RequisitionCorrectionNumberSequences",
                columns: table => new
                {
                    Year = table.Column<int>(type: "int", nullable: false),
                    Month = table.Column<int>(type: "int", nullable: false),
                    LastNumber = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequisitionCorrectionNumberSequences", x => new { x.Year, x.Month });
                    table.CheckConstraint("CK_RequisitionCorrectionNumberSequences_Month", "[Month] >= 1 AND [Month] <= 12");
                });

            migrationBuilder.CreateTable(
                name: "RequisitionIssuanceCorrections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReferenceNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IssuanceDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CorrectedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CorrectedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequisitionIssuanceCorrections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequisitionIssuanceCorrections_Requisitions_RequisitionId",
                        column: x => x.RequisitionId,
                        principalTable: "Requisitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RequisitionIssuanceReturns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReferenceNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IssuanceDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReturnedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReturnedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequisitionIssuanceReturns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequisitionIssuanceReturns_Requisitions_RequisitionId",
                        column: x => x.RequisitionId,
                        principalTable: "Requisitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RequisitionReturnNumberSequences",
                columns: table => new
                {
                    Year = table.Column<int>(type: "int", nullable: false),
                    Month = table.Column<int>(type: "int", nullable: false),
                    LastNumber = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequisitionReturnNumberSequences", x => new { x.Year, x.Month });
                    table.CheckConstraint("CK_RequisitionReturnNumberSequences_Month", "[Month] >= 1 AND [Month] <= 12");
                });

            migrationBuilder.CreateTable(
                name: "RequisitionIssuanceCorrectionItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CorrectionDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IssuanceItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OriginalQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    CorrectedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequisitionIssuanceCorrectionItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequisitionIssuanceCorrectionItems_RequisitionIssuanceCorrections_CorrectionDocumentId",
                        column: x => x.CorrectionDocumentId,
                        principalTable: "RequisitionIssuanceCorrections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RequisitionIssuanceCorrectionItems_RequisitionIssuanceItems_IssuanceItemId",
                        column: x => x.IssuanceItemId,
                        principalTable: "RequisitionIssuanceItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RequisitionIssuanceReturnItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReturnDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IssuanceItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StorageLocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuantityReturned = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequisitionIssuanceReturnItems", x => x.Id);
                    table.CheckConstraint("CK_RequisitionIssuanceReturnItems_QuantityReturned", "[QuantityReturned] > 0");
                    table.ForeignKey(
                        name: "FK_RequisitionIssuanceReturnItems_RequisitionIssuanceItems_IssuanceItemId",
                        column: x => x.IssuanceItemId,
                        principalTable: "RequisitionIssuanceItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RequisitionIssuanceReturnItems_RequisitionIssuanceReturns_ReturnDocumentId",
                        column: x => x.ReturnDocumentId,
                        principalTable: "RequisitionIssuanceReturns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuanceCorrectionItems_CorrectionDocumentId",
                table: "RequisitionIssuanceCorrectionItems",
                column: "CorrectionDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuanceCorrectionItems_IssuanceItemId",
                table: "RequisitionIssuanceCorrectionItems",
                column: "IssuanceItemId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuanceCorrections_ReferenceNumber",
                table: "RequisitionIssuanceCorrections",
                column: "ReferenceNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuanceCorrections_RequisitionId_ClientRequestId",
                table: "RequisitionIssuanceCorrections",
                columns: new[] { "RequisitionId", "ClientRequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuanceReturnItems_IssuanceItemId",
                table: "RequisitionIssuanceReturnItems",
                column: "IssuanceItemId");

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuanceReturnItems_ReturnDocumentId_IssuanceItemId",
                table: "RequisitionIssuanceReturnItems",
                columns: new[] { "ReturnDocumentId", "IssuanceItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuanceReturns_ReferenceNumber",
                table: "RequisitionIssuanceReturns",
                column: "ReferenceNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuanceReturns_RequisitionId_ClientRequestId",
                table: "RequisitionIssuanceReturns",
                columns: new[] { "RequisitionId", "ClientRequestId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RequisitionCorrectionNumberSequences");

            migrationBuilder.DropTable(
                name: "RequisitionIssuanceCorrectionItems");

            migrationBuilder.DropTable(
                name: "RequisitionIssuanceReturnItems");

            migrationBuilder.DropTable(
                name: "RequisitionReturnNumberSequences");

            migrationBuilder.DropTable(
                name: "RequisitionIssuanceCorrections");

            migrationBuilder.DropTable(
                name: "RequisitionIssuanceReturns");
        }
    }
}
