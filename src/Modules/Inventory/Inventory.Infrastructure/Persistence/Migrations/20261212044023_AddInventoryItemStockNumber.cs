using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryItemStockNumber : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "StockNumber",
                table: "InventoryItems",
                type: "nvarchar(6)",
                maxLength: 6,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "InventoryItemNumberSequences",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    LastNumber = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryItemNumberSequences", x => x.Id);
                    table.CheckConstraint("CK_InventoryItemNumberSequences_LastNumber", "[LastNumber] >= 0");
                    table.CheckConstraint("CK_InventoryItemNumberSequences_Singleton", "[Id] = 1");
                });

            migrationBuilder.InsertData(
                table: "InventoryItemNumberSequences",
                columns: new[] { "Id", "LastNumber" },
                values: new object[] { 1, 0 });

            // A six-digit stock number can represent at most 999999 items.
            // Stop before touching any row when the existing data cannot fit.
            migrationBuilder.Sql(
                """
                IF (
                    SELECT COUNT_BIG(*)
                    FROM dbo.InventoryItems
                ) > 999999
                BEGIN
                    THROW 51000, 'Cannot backfill StockNumber: the InventoryItems table contains more than 999999 records.', 1;
                END;
                """);

            // Deterministically number existing items by ItemCode. ItemCode is
            // unique, so every existing row receives a distinct stock number and
            // no existing column value is modified.
            migrationBuilder.Sql(
                """
                ;WITH NumberedItems AS
                (
                    SELECT
                        [Id],
                        ROW_NUMBER() OVER (
                            ORDER BY [ItemCode] ASC, [Id] ASC
                        ) AS [RowNumber]
                    FROM dbo.InventoryItems
                )
                UPDATE item
                SET item.[StockNumber] =
                    RIGHT('000000' + CONVERT(varchar(10), numbered.[RowNumber]), 6)
                FROM dbo.InventoryItems AS item
                INNER JOIN NumberedItems AS numbered
                    ON numbered.[Id] = item.[Id];
                """);

            migrationBuilder.AlterColumn<string>(
                name: "StockNumber",
                table: "InventoryItems",
                type: "nvarchar(6)",
                maxLength: 6,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(6)",
                oldMaxLength: 6,
                oldNullable: true);

            // Continue new assignments after the highest reserved number.
            migrationBuilder.Sql(
                """
                UPDATE dbo.InventoryItemNumberSequences
                SET [LastNumber] =
                (
                    SELECT COUNT_BIG(*)
                    FROM dbo.InventoryItems
                )
                WHERE [Id] = 1;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_StockNumber",
                table: "InventoryItems",
                column: "StockNumber",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryItems_StockNumber",
                table: "InventoryItems",
                sql: "[StockNumber] LIKE '[0-9][0-9][0-9][0-9][0-9][0-9]'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InventoryItemNumberSequences");

            migrationBuilder.DropIndex(
                name: "IX_InventoryItems_StockNumber",
                table: "InventoryItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryItems_StockNumber",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "StockNumber",
                table: "InventoryItems");
        }
    }
}
