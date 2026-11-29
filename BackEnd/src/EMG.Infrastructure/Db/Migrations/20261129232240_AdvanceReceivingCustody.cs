using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EMG.Infrastructure.Db.Migrations
{
    /// <inheritdoc />
    public partial class AdvanceReceivingCustody : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReceivingCustodianId",
                table: "advance_payments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceivingCustody",
                table: "advance_payments",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_advance_payments_ProjectId_Currency_Reference",
                table: "advance_payments",
                columns: new[] { "ProjectId", "Currency", "Reference" },
                unique: true,
                filter: " \"ReceivingCustody\" IS NOT NULL ");

            migrationBuilder.CreateIndex(
                name: "IX_advance_payments_ReceivingCustodianId_ProjectId",
                table: "advance_payments",
                columns: new[] { "ReceivingCustodianId", "ProjectId" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_advance_receipt_custody",
                table: "advance_payments",
                sql: "(\"ReceivingCustody\" IS NULL AND \"ReceivingCustodianId\" IS NULL) OR (\"ReceivingCustody\" IS NOT NULL AND ((\"ReceivingCustody\" = 'office' AND \"ReceivingCustodianId\" IS NULL) OR (\"ReceivingCustody\" = 'engineer' AND \"ReceivingCustodianId\" IS NOT NULL)))");

            migrationBuilder.AddForeignKey(
                name: "FK_advance_payments_user_project_assignments_ReceivingCustodia~",
                table: "advance_payments",
                columns: new[] { "ReceivingCustodianId", "ProjectId" },
                principalTable: "user_project_assignments",
                principalColumns: new[] { "UserId", "ProjectId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_advance_payments_user_project_assignments_ReceivingCustodia~",
                table: "advance_payments");

            migrationBuilder.DropIndex(
                name: "IX_advance_payments_ProjectId_Currency_Reference",
                table: "advance_payments");

            migrationBuilder.DropIndex(
                name: "IX_advance_payments_ReceivingCustodianId_ProjectId",
                table: "advance_payments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_advance_receipt_custody",
                table: "advance_payments");

            migrationBuilder.DropColumn(
                name: "ReceivingCustodianId",
                table: "advance_payments");

            migrationBuilder.DropColumn(
                name: "ReceivingCustody",
                table: "advance_payments");
        }
    }
}
