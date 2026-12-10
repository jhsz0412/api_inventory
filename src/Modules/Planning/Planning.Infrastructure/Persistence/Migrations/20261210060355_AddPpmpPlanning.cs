using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Planning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPpmpPlanning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_FiscalYears_DateRange",
                table: "FiscalYears");

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "FiscalYears",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "FiscalYears",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "FiscalYears",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAtUtc",
                table: "FiscalYears",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            // Backfill the new columns for fiscal years created before this
            // migration. The date-based code keeps every legacy row unique.
            migrationBuilder.Sql(
                """
                UPDATE [FiscalYears]
                SET [Code] = CONCAT('FY-', CONVERT(varchar(8), [StartDate], 112)),
                    [Status] = CASE WHEN [IsActive] = 1 THEN 'Open' ELSE 'Closed' END,
                    [UpdatedAtUtc] = [CreatedAtUtc]
                WHERE [Code] = ''
                   OR [Status] = ''
                   OR [UpdatedAtUtc] = '0001-01-01T00:00:00';
                """);

            migrationBuilder.CreateTable(
                name: "Ppmps",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FiscalYearId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    TotalEstimatedBudget = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ApprovedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ppmps", x => x.Id);
                    table.CheckConstraint("CK_Ppmps_TotalEstimatedBudget", "[TotalEstimatedBudget] >= 0");
                    table.ForeignKey(
                        name: "FK_Ppmps_FiscalYears_FiscalYearId",
                        column: x => x.FiscalYearId,
                        principalTable: "FiscalYears",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PpmpApprovalHistories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PpmpId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    ActorEmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PreviousStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    NewStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Comments = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PpmpApprovalHistories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PpmpApprovalHistories_Ppmps_PpmpId",
                        column: x => x.PpmpId,
                        principalTable: "Ppmps",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PpmpItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PpmpId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InventoryItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlannedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    EstimatedUnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    EstimatedTotalCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    ApprovedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    ApprovedUnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    ApprovedTotalCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PpmpItems", x => x.Id);
                    table.CheckConstraint("CK_PpmpItems_ApprovedQuantity", "[ApprovedQuantity] IS NULL OR [ApprovedQuantity] > 0");
                    table.CheckConstraint("CK_PpmpItems_EstimatedUnitCost", "[EstimatedUnitCost] >= 0");
                    table.CheckConstraint("CK_PpmpItems_PlannedQuantity", "[PlannedQuantity] > 0");
                    table.ForeignKey(
                        name: "FK_PpmpItems_Ppmps_PpmpId",
                        column: x => x.PpmpId,
                        principalTable: "Ppmps",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FiscalYears_Code",
                table: "FiscalYears",
                column: "Code",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_FiscalYears_DateRange",
                table: "FiscalYears",
                sql: "[EndDate] > [StartDate]");

            migrationBuilder.CreateIndex(
                name: "IX_PpmpApprovalHistories_PpmpId_OccurredAtUtc",
                table: "PpmpApprovalHistories",
                columns: new[] { "PpmpId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PpmpItems_InventoryItemId",
                table: "PpmpItems",
                column: "InventoryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_PpmpItems_PpmpId_InventoryItemId",
                table: "PpmpItems",
                columns: new[] { "PpmpId", "InventoryItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Ppmps_FiscalYearId_Code",
                table: "Ppmps",
                columns: new[] { "FiscalYearId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Ppmps_FiscalYearId_DepartmentId",
                table: "Ppmps",
                columns: new[] { "FiscalYearId", "DepartmentId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PpmpApprovalHistories");

            migrationBuilder.DropTable(
                name: "PpmpItems");

            migrationBuilder.DropTable(
                name: "Ppmps");

            migrationBuilder.DropIndex(
                name: "IX_FiscalYears_Code",
                table: "FiscalYears");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FiscalYears_DateRange",
                table: "FiscalYears");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "FiscalYears");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "FiscalYears");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "FiscalYears");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "FiscalYears");

            migrationBuilder.AddCheckConstraint(
                name: "CK_FiscalYears_DateRange",
                table: "FiscalYears",
                sql: "[EndDate] >= [StartDate]");
        }
    }
}
