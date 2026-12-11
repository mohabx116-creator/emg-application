using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EMG.Infrastructure.Db.Migrations
{
    /// <inheritdoc />
    public partial class AddReceiptSettlementLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AdvancePaymentId",
                table: "supplier_payments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AdvancePaymentId",
                table: "site_movement_settlements",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SourceEntityId",
                table: "site_movement_settlements",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceEntityType",
                table: "site_movement_settlements",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AdvancePaymentId",
                table: "contractor_payments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ContractorPaymentId",
                table: "advance_allocations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SiteMovementSettlementId",
                table: "advance_allocations",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payments_AdvancePaymentId",
                table: "supplier_payments",
                column: "AdvancePaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_site_movement_settlements_AdvancePaymentId",
                table: "site_movement_settlements",
                column: "AdvancePaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_site_movement_settlements_SourceEntityType_SourceEntityId",
                table: "site_movement_settlements",
                columns: new[] { "SourceEntityType", "SourceEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_contractor_payments_AdvancePaymentId",
                table: "contractor_payments",
                column: "AdvancePaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_advance_allocations_ContractorPaymentId",
                table: "advance_allocations",
                column: "ContractorPaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_advance_allocations_SiteMovementSettlementId",
                table: "advance_allocations",
                column: "SiteMovementSettlementId");

            migrationBuilder.AddForeignKey(
                name: "FK_advance_allocations_contractor_payments_ContractorPaymentId",
                table: "advance_allocations",
                column: "ContractorPaymentId",
                principalTable: "contractor_payments",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_advance_allocations_site_movement_settlements_SiteMovementS~",
                table: "advance_allocations",
                column: "SiteMovementSettlementId",
                principalTable: "site_movement_settlements",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_contractor_payments_advance_payments_AdvancePaymentId",
                table: "contractor_payments",
                column: "AdvancePaymentId",
                principalTable: "advance_payments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_site_movement_settlements_advance_payments_AdvancePaymentId",
                table: "site_movement_settlements",
                column: "AdvancePaymentId",
                principalTable: "advance_payments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_supplier_payments_advance_payments_AdvancePaymentId",
                table: "supplier_payments",
                column: "AdvancePaymentId",
                principalTable: "advance_payments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_advance_allocations_contractor_payments_ContractorPaymentId",
                table: "advance_allocations");

            migrationBuilder.DropForeignKey(
                name: "FK_advance_allocations_site_movement_settlements_SiteMovementS~",
                table: "advance_allocations");

            migrationBuilder.DropForeignKey(
                name: "FK_contractor_payments_advance_payments_AdvancePaymentId",
                table: "contractor_payments");

            migrationBuilder.DropForeignKey(
                name: "FK_site_movement_settlements_advance_payments_AdvancePaymentId",
                table: "site_movement_settlements");

            migrationBuilder.DropForeignKey(
                name: "FK_supplier_payments_advance_payments_AdvancePaymentId",
                table: "supplier_payments");

            migrationBuilder.DropIndex(
                name: "IX_supplier_payments_AdvancePaymentId",
                table: "supplier_payments");

            migrationBuilder.DropIndex(
                name: "IX_site_movement_settlements_AdvancePaymentId",
                table: "site_movement_settlements");

            migrationBuilder.DropIndex(
                name: "IX_site_movement_settlements_SourceEntityType_SourceEntityId",
                table: "site_movement_settlements");

            migrationBuilder.DropIndex(
                name: "IX_contractor_payments_AdvancePaymentId",
                table: "contractor_payments");

            migrationBuilder.DropIndex(
                name: "IX_advance_allocations_ContractorPaymentId",
                table: "advance_allocations");

            migrationBuilder.DropIndex(
                name: "IX_advance_allocations_SiteMovementSettlementId",
                table: "advance_allocations");

            migrationBuilder.DropColumn(
                name: "AdvancePaymentId",
                table: "supplier_payments");

            migrationBuilder.DropColumn(
                name: "AdvancePaymentId",
                table: "site_movement_settlements");

            migrationBuilder.DropColumn(
                name: "SourceEntityId",
                table: "site_movement_settlements");

            migrationBuilder.DropColumn(
                name: "SourceEntityType",
                table: "site_movement_settlements");

            migrationBuilder.DropColumn(
                name: "AdvancePaymentId",
                table: "contractor_payments");

            migrationBuilder.DropColumn(
                name: "ContractorPaymentId",
                table: "advance_allocations");

            migrationBuilder.DropColumn(
                name: "SiteMovementSettlementId",
                table: "advance_allocations");
        }
    }
}
