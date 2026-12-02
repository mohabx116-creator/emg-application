using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EMG.Infrastructure.Db.Migrations;

public partial class ContractorSiteMovementAttribution : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "SiteMovementId",
            table: "contractor_payments",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_contractor_payments_SiteMovementId",
            table: "contractor_payments",
            column: "SiteMovementId");

        migrationBuilder.AddForeignKey(
            name: "FK_contractor_payments_site_movements_SiteMovementId",
            table: "contractor_payments",
            column: "SiteMovementId",
            principalTable: "site_movements",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_contractor_payments_site_movements_SiteMovementId",
            table: "contractor_payments");

        migrationBuilder.DropIndex(
            name: "IX_contractor_payments_SiteMovementId",
            table: "contractor_payments");

        migrationBuilder.DropColumn(
            name: "SiteMovementId",
            table: "contractor_payments");
    }
}
