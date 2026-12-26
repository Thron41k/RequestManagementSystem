using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RequestManagement.Server.Data;

#nullable disable

namespace RequestManagement.Server.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261226150000_WarehouseScanTransferExpenseLinks")]
public partial class WarehouseScanTransferExpenseLinks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Expenses_ClientIssueId",
            table: "Expenses");

        // Backfill split expense rows from older WarehouseScan uploads. Only
        // assign a link when the matching transfer identity points to one
        // incoming record; ambiguous historical rows remain unmodified.
        migrationBuilder.Sql("""
            WITH transfer_candidates AS (
                SELECT
                    incoming."ClientIssueId",
                    incoming."Code",
                    incoming."Date",
                    incoming."InWarehouseId",
                    destination_stock."NomenclatureId",
                    anchor."EquipmentId",
                    anchor."DriverId",
                    COUNT(*) OVER (
                        PARTITION BY
                            incoming."Code",
                            incoming."Date",
                            incoming."InWarehouseId",
                            destination_stock."NomenclatureId",
                            anchor."EquipmentId",
                            anchor."DriverId"
                    ) AS "CandidateCount"
                FROM "Incomings" AS incoming
                INNER JOIN "Stocks" AS destination_stock
                    ON destination_stock."Id" = incoming."StockId"
                INNER JOIN "Expenses" AS anchor
                    ON anchor."ClientIssueId" = incoming."ClientIssueId"
                WHERE incoming."ClientIssueId" IS NOT NULL
                    AND incoming."DocType" = 'Перемещение WarehouseScan'
            )
            UPDATE "Expenses" AS expense
            SET "ClientIssueId" = candidate."ClientIssueId"
            FROM transfer_candidates AS candidate
            INNER JOIN "Stocks" AS source_stock
                ON source_stock."Id" = expense."StockId"
            WHERE expense."ClientIssueId" IS NULL
                AND candidate."CandidateCount" = 1
                AND expense."Code" = candidate."Code"
                AND expense."Date" = candidate."Date"
                AND expense."EquipmentId" = candidate."EquipmentId"
                AND expense."DriverId" = candidate."DriverId"
                AND source_stock."WarehouseId" = candidate."InWarehouseId"
                AND source_stock."NomenclatureId" = candidate."NomenclatureId";
            """);

        migrationBuilder.CreateIndex(
            name: "IX_Expenses_ClientIssueId",
            table: "Expenses",
            column: "ClientIssueId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Keep one idempotency anchor per issue before restoring the former
        // unique index. Additional split rows become unlinked again.
        migrationBuilder.Sql("""
            WITH ranked_expenses AS (
                SELECT
                    "Id",
                    ROW_NUMBER() OVER (
                        PARTITION BY "ClientIssueId"
                        ORDER BY "Id"
                    ) AS "RowNumber"
                FROM "Expenses"
                WHERE "ClientIssueId" IS NOT NULL
            )
            UPDATE "Expenses" AS expense
            SET "ClientIssueId" = NULL
            FROM ranked_expenses AS ranked
            WHERE expense."Id" = ranked."Id"
                AND ranked."RowNumber" > 1;
            """);

        migrationBuilder.DropIndex(
            name: "IX_Expenses_ClientIssueId",
            table: "Expenses");

        migrationBuilder.CreateIndex(
            name: "IX_Expenses_ClientIssueId",
            table: "Expenses",
            column: "ClientIssueId",
            unique: true);
    }
}
