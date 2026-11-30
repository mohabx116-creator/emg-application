using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EMG.Infrastructure.Db.Migrations
{
    /// <inheritdoc />
    public partial class CustodyPaymentAttribution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "FinancedAmount",
                table: "supplier_payments",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "FinancingKind",
                table: "supplier_payments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FinancingReference",
                table: "supplier_payments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PayingCustodianId",
                table: "supplier_payments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FinancedAmount",
                table: "site_movement_settlements",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "FinancingKind",
                table: "site_movement_settlements",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FinancingReference",
                table: "site_movement_settlements",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PayingCustodianId",
                table: "site_movement_settlements",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FinancedAmount",
                table: "contractor_payments",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "FinancingKind",
                table: "contractor_payments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FinancingReference",
                table: "contractor_payments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PayingCustodianId",
                table: "contractor_payments",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FinancedAmount",
                table: "supplier_payments");

            migrationBuilder.DropColumn(
                name: "FinancingKind",
                table: "supplier_payments");

            migrationBuilder.DropColumn(
                name: "FinancingReference",
                table: "supplier_payments");

            migrationBuilder.DropColumn(
                name: "PayingCustodianId",
                table: "supplier_payments");

            migrationBuilder.DropColumn(
                name: "FinancedAmount",
                table: "site_movement_settlements");

            migrationBuilder.DropColumn(
                name: "FinancingKind",
                table: "site_movement_settlements");

            migrationBuilder.DropColumn(
                name: "FinancingReference",
                table: "site_movement_settlements");

            migrationBuilder.DropColumn(
                name: "PayingCustodianId",
                table: "site_movement_settlements");

            migrationBuilder.DropColumn(
                name: "FinancedAmount",
                table: "contractor_payments");

            migrationBuilder.DropColumn(
                name: "FinancingKind",
                table: "contractor_payments");

            migrationBuilder.DropColumn(
                name: "FinancingReference",
                table: "contractor_payments");

            migrationBuilder.DropColumn(
                name: "PayingCustodianId",
                table: "contractor_payments");
        }
    }
}
