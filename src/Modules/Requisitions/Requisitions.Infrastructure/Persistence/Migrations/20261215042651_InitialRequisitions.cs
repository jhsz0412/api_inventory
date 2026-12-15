using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Requisitions.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialRequisitions : Migration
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
                name: "RequisitionIssuanceNumberSequences",
                columns: table => new
                {
                    Year = table.Column<int>(type: "int", nullable: false),
                    Month = table.Column<int>(type: "int", nullable: false),
                    LastNumber = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequisitionIssuanceNumberSequences", x => new { x.Year, x.Month });
                    table.CheckConstraint("CK_RequisitionIssuanceNumberSequences_Month", "[Month] >= 1 AND [Month] <= 12");
                });

            migrationBuilder.CreateTable(
                name: "RequisitionNumberSequences",
                columns: table => new
                {
                    Year = table.Column<int>(type: "int", nullable: false),
                    Month = table.Column<int>(type: "int", nullable: false),
                    LastNumber = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequisitionNumberSequences", x => new { x.Year, x.Month });
                    table.CheckConstraint("CK_RequisitionNumberSequences_LastNumber", "[LastNumber] >= 0");
                    table.CheckConstraint("CK_RequisitionNumberSequences_Month", "[Month] >= 1 AND [Month] <= 12");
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
                name: "Requisitions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequisitionNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    RequestedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReceivedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FiscalYearId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Requisitions", x => x.Id);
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
                name: "RequisitionIssuances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IssuanceNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IssuedByEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IssuedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Remarks = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequisitionIssuances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequisitionIssuances_Requisitions_RequisitionId",
                        column: x => x.RequisitionId,
                        principalTable: "Requisitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RequisitionItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PPMPItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuantityRequested = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    FulfilledQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    EstimatedUnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequisitionItems", x => x.Id);
                    table.CheckConstraint("CK_RequisitionItems_EstimatedUnitCost", "[EstimatedUnitCost] >= 0");
                    table.CheckConstraint("CK_RequisitionItems_FulfilledQuantity", "[FulfilledQuantity] >= 0");
                    table.CheckConstraint("CK_RequisitionItems_QuantityRequested", "[QuantityRequested] > 0");
                    table.ForeignKey(
                        name: "FK_RequisitionItems_Requisitions_RequisitionId",
                        column: x => x.RequisitionId,
                        principalTable: "Requisitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RequisitionIssuanceItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IssuanceDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequisitionItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StorageLocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuantityIssued = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequisitionIssuanceItems", x => x.Id);
                    table.CheckConstraint("CK_RequisitionIssuanceItems_QuantityIssued", "[QuantityIssued] > 0");
                    table.ForeignKey(
                        name: "FK_RequisitionIssuanceItems_RequisitionIssuances_IssuanceDocumentId",
                        column: x => x.IssuanceDocumentId,
                        principalTable: "RequisitionIssuances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RequisitionIssuanceItems_RequisitionItems_RequisitionItemId",
                        column: x => x.RequisitionItemId,
                        principalTable: "RequisitionItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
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
                name: "IX_RequisitionIssuanceItems_InventoryItemId",
                table: "RequisitionIssuanceItems",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuanceItems_IssuanceDocumentId_InventoryItemId_StorageLocationId",
                table: "RequisitionIssuanceItems",
                columns: new[] { "IssuanceDocumentId", "InventoryItemId", "StorageLocationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuanceItems_IssuanceDocumentId_RequisitionItemId",
                table: "RequisitionIssuanceItems",
                columns: new[] { "IssuanceDocumentId", "RequisitionItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuanceItems_RequisitionItemId",
                table: "RequisitionIssuanceItems",
                column: "RequisitionItemId");

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuanceItems_StorageLocationId",
                table: "RequisitionIssuanceItems",
                column: "StorageLocationId");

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

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuances_IssuanceNumber",
                table: "RequisitionIssuances",
                column: "IssuanceNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuances_IssuedByEmployeeId",
                table: "RequisitionIssuances",
                column: "IssuedByEmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionIssuances_RequisitionId",
                table: "RequisitionIssuances",
                column: "RequisitionId");

            migrationBuilder.CreateIndex(
                name: "UX_RequisitionIssuances_RequisitionId_ClientRequestId",
                table: "RequisitionIssuances",
                columns: new[] { "RequisitionId", "ClientRequestId" },
                unique: true,
                filter: "[ClientRequestId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionItems_PPMPItemId",
                table: "RequisitionItems",
                column: "PPMPItemId");

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionItems_RequisitionId_InventoryItemId",
                table: "RequisitionItems",
                columns: new[] { "RequisitionId", "InventoryItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequisitionItems_RequisitionId_PPMPItemId",
                table: "RequisitionItems",
                columns: new[] { "RequisitionId", "PPMPItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Requisitions_ReceivedByEmployeeId",
                table: "Requisitions",
                column: "ReceivedByEmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_Requisitions_RequisitionNumber",
                table: "Requisitions",
                column: "RequisitionNumber",
                unique: true);

            // Employees, InventoryItems, and StorageLocations live in other
            // module DbContexts, so EF Core cannot model these relationships.
            // The database-level foreign keys are added here to preserve
            // referential integrity and issuance history. ON DELETE NO ACTION
            // keeps historical documents from being cascaded away.
            migrationBuilder.Sql(
                "IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys " +
                "WHERE name = N'FK_Requisitions_Employees_ReceivedByEmployeeId') " +
                "ALTER TABLE [Requisitions] ADD CONSTRAINT " +
                "[FK_Requisitions_Employees_ReceivedByEmployeeId] FOREIGN KEY " +
                "([ReceivedByEmployeeId]) REFERENCES [Employees] ([Id]) " +
                "ON DELETE NO ACTION;");

            migrationBuilder.Sql(
                "IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys " +
                "WHERE name = N'FK_RequisitionIssuances_Employees_IssuedByEmployeeId') " +
                "ALTER TABLE [RequisitionIssuances] ADD CONSTRAINT " +
                "[FK_RequisitionIssuances_Employees_IssuedByEmployeeId] FOREIGN KEY " +
                "([IssuedByEmployeeId]) REFERENCES [Employees] ([Id]) " +
                "ON DELETE NO ACTION;");

            migrationBuilder.Sql(
                "IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys " +
                "WHERE name = N'FK_RequisitionIssuanceItems_InventoryItems_InventoryItemId') " +
                "ALTER TABLE [RequisitionIssuanceItems] ADD CONSTRAINT " +
                "[FK_RequisitionIssuanceItems_InventoryItems_InventoryItemId] FOREIGN KEY " +
                "([InventoryItemId]) REFERENCES [InventoryItems] ([Id]) " +
                "ON DELETE NO ACTION;");

            migrationBuilder.Sql(
                "IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys " +
                "WHERE name = N'FK_RequisitionIssuanceItems_StorageLocations_StorageLocationId') " +
                "ALTER TABLE [RequisitionIssuanceItems] ADD CONSTRAINT " +
                "[FK_RequisitionIssuanceItems_StorageLocations_StorageLocationId] FOREIGN KEY " +
                "([StorageLocationId]) REFERENCES [StorageLocations] ([Id]) " +
                "ON DELETE NO ACTION;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Dropped first because the referenced tables belong to the
            // Organization and Inventory modules.
            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM sys.foreign_keys " +
                "WHERE name = N'FK_RequisitionIssuanceItems_StorageLocations_StorageLocationId') " +
                "ALTER TABLE [RequisitionIssuanceItems] DROP CONSTRAINT " +
                "[FK_RequisitionIssuanceItems_StorageLocations_StorageLocationId];");

            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM sys.foreign_keys " +
                "WHERE name = N'FK_RequisitionIssuanceItems_InventoryItems_InventoryItemId') " +
                "ALTER TABLE [RequisitionIssuanceItems] DROP CONSTRAINT " +
                "[FK_RequisitionIssuanceItems_InventoryItems_InventoryItemId];");

            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM sys.foreign_keys " +
                "WHERE name = N'FK_RequisitionIssuances_Employees_IssuedByEmployeeId') " +
                "ALTER TABLE [RequisitionIssuances] DROP CONSTRAINT " +
                "[FK_RequisitionIssuances_Employees_IssuedByEmployeeId];");

            migrationBuilder.Sql(
                "IF EXISTS (SELECT 1 FROM sys.foreign_keys " +
                "WHERE name = N'FK_Requisitions_Employees_ReceivedByEmployeeId') " +
                "ALTER TABLE [Requisitions] DROP CONSTRAINT " +
                "[FK_Requisitions_Employees_ReceivedByEmployeeId];");

            migrationBuilder.DropTable(
                name: "RequisitionCorrectionNumberSequences");

            migrationBuilder.DropTable(
                name: "RequisitionIssuanceCorrectionItems");

            migrationBuilder.DropTable(
                name: "RequisitionIssuanceNumberSequences");

            migrationBuilder.DropTable(
                name: "RequisitionIssuanceReturnItems");

            migrationBuilder.DropTable(
                name: "RequisitionNumberSequences");

            migrationBuilder.DropTable(
                name: "RequisitionReturnNumberSequences");

            migrationBuilder.DropTable(
                name: "RequisitionIssuanceCorrections");

            migrationBuilder.DropTable(
                name: "RequisitionIssuanceItems");

            migrationBuilder.DropTable(
                name: "RequisitionIssuanceReturns");

            migrationBuilder.DropTable(
                name: "RequisitionIssuances");

            migrationBuilder.DropTable(
                name: "RequisitionItems");

            migrationBuilder.DropTable(
                name: "Requisitions");
        }
    }
}
