using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Requisitions.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRequisitionIssuanceDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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
                name: "RequisitionIssuances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IssuanceNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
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
                name: "UX_RequisitionIssuances_RequisitionId_Issued",
                table: "RequisitionIssuances",
                column: "RequisitionId",
                unique: true,
                filter: "[Status] = 'Issued'");

            // Employees, InventoryItems, and StorageLocations live in other
            // module DbContexts, so EF Core cannot model these relationships.
            // The database-level foreign keys are added here to preserve
            // referential integrity and issuance history. ON DELETE NO ACTION
            // keeps historical issuance documents from being cascaded away.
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

            migrationBuilder.DropTable(
                name: "RequisitionIssuanceItems");

            migrationBuilder.DropTable(
                name: "RequisitionIssuanceNumberSequences");

            migrationBuilder.DropTable(
                name: "RequisitionIssuances");
        }
    }
}
