using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RequestManagement.Server.Data;

#nullable disable

namespace RequestManagement.Server.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261226090000_AddWarehouseScanIssueIdempotency")]
public partial class AddWarehouseScanIssueIdempotency : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ClientIssueId",
            table: "Expenses",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ClientIssueId",
            table: "Incomings",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Expenses_ClientIssueId",
            table: "Expenses",
            column: "ClientIssueId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Incomings_ClientIssueId",
            table: "Incomings",
            column: "ClientIssueId",
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(name: "IX_Expenses_ClientIssueId", table: "Expenses");
        migrationBuilder.DropIndex(name: "IX_Incomings_ClientIssueId", table: "Incomings");
        migrationBuilder.DropColumn(name: "ClientIssueId", table: "Expenses");
        migrationBuilder.DropColumn(name: "ClientIssueId", table: "Incomings");
    }
}
