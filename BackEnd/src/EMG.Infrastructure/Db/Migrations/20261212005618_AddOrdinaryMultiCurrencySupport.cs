using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EMG.Infrastructure.Db.Migrations
{
    /// <inheritdoc />
    public partial class AddOrdinaryMultiCurrencySupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "supplier_supplies",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "EGP");

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "supplier_payments",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "EGP");

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "steel_records",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "EGP");

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "finishing_records",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "EGP");

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "excavation_records",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "EGP");

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "concrete_records",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "EGP");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Currency",
                table: "supplier_supplies");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "supplier_payments");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "steel_records");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "finishing_records");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "excavation_records");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "concrete_records");
        }
    }
}
