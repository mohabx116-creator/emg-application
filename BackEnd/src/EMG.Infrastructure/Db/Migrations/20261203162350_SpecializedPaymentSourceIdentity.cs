using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EMG.Infrastructure.Db.Migrations
{
    /// <inheritdoc />
    public partial class SpecializedPaymentSourceIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SourceEntityId",
                table: "supplier_payments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceEntityType",
                table: "supplier_payments",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SourceEntityId",
                table: "contractor_payments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceEntityType",
                table: "contractor_payments",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payments_SourceEntityType_SourceEntityId",
                table: "supplier_payments",
                columns: new[] { "SourceEntityType", "SourceEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_contractor_payments_SourceEntityType_SourceEntityId",
                table: "contractor_payments",
                columns: new[] { "SourceEntityType", "SourceEntityId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_supplier_payments_SourceEntityType_SourceEntityId",
                table: "supplier_payments");

            migrationBuilder.DropIndex(
                name: "IX_contractor_payments_SourceEntityType_SourceEntityId",
                table: "contractor_payments");

            migrationBuilder.DropColumn(
                name: "SourceEntityId",
                table: "supplier_payments");

            migrationBuilder.DropColumn(
                name: "SourceEntityType",
                table: "supplier_payments");

            migrationBuilder.DropColumn(
                name: "SourceEntityId",
                table: "contractor_payments");

            migrationBuilder.DropColumn(
                name: "SourceEntityType",
                table: "contractor_payments");
        }
    }
}
