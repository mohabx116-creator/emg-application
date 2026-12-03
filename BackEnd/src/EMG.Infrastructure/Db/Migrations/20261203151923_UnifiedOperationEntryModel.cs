using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EMG.Infrastructure.Db.Migrations
{
    /// <inheritdoc />
    public partial class UnifiedOperationEntryModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ContractorId",
                table: "steel_records",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ContractorId",
                table: "finishing_records",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ContractorId",
                table: "excavation_records",
                type: "integer",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "ElementType",
                table: "concrete_records",
                type: "character varying(150)",
                maxLength: 150,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(150)",
                oldMaxLength: 150);

            migrationBuilder.AddColumn<int>(
                name: "ContractorId",
                table: "concrete_records",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_steel_records_ContractorId",
                table: "steel_records",
                column: "ContractorId");

            migrationBuilder.CreateIndex(
                name: "IX_steel_records_ProjectId_ContractorId",
                table: "steel_records",
                columns: new[] { "ProjectId", "ContractorId" });

            migrationBuilder.CreateIndex(
                name: "IX_finishing_records_ContractorId",
                table: "finishing_records",
                column: "ContractorId");

            migrationBuilder.CreateIndex(
                name: "IX_finishing_records_ProjectId_ContractorId",
                table: "finishing_records",
                columns: new[] { "ProjectId", "ContractorId" });

            migrationBuilder.CreateIndex(
                name: "IX_excavation_records_ContractorId",
                table: "excavation_records",
                column: "ContractorId");

            migrationBuilder.CreateIndex(
                name: "IX_excavation_records_ProjectId_ContractorId",
                table: "excavation_records",
                columns: new[] { "ProjectId", "ContractorId" });

            migrationBuilder.CreateIndex(
                name: "IX_concrete_records_ContractorId",
                table: "concrete_records",
                column: "ContractorId");

            migrationBuilder.CreateIndex(
                name: "IX_concrete_records_ProjectId_ContractorId",
                table: "concrete_records",
                columns: new[] { "ProjectId", "ContractorId" });

            migrationBuilder.AddForeignKey(
                name: "FK_concrete_records_contractors_ContractorId",
                table: "concrete_records",
                column: "ContractorId",
                principalTable: "contractors",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_excavation_records_contractors_ContractorId",
                table: "excavation_records",
                column: "ContractorId",
                principalTable: "contractors",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_finishing_records_contractors_ContractorId",
                table: "finishing_records",
                column: "ContractorId",
                principalTable: "contractors",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_steel_records_contractors_ContractorId",
                table: "steel_records",
                column: "ContractorId",
                principalTable: "contractors",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_concrete_records_contractors_ContractorId",
                table: "concrete_records");

            migrationBuilder.DropForeignKey(
                name: "FK_excavation_records_contractors_ContractorId",
                table: "excavation_records");

            migrationBuilder.DropForeignKey(
                name: "FK_finishing_records_contractors_ContractorId",
                table: "finishing_records");

            migrationBuilder.DropForeignKey(
                name: "FK_steel_records_contractors_ContractorId",
                table: "steel_records");

            migrationBuilder.DropIndex(
                name: "IX_steel_records_ContractorId",
                table: "steel_records");

            migrationBuilder.DropIndex(
                name: "IX_steel_records_ProjectId_ContractorId",
                table: "steel_records");

            migrationBuilder.DropIndex(
                name: "IX_finishing_records_ContractorId",
                table: "finishing_records");

            migrationBuilder.DropIndex(
                name: "IX_finishing_records_ProjectId_ContractorId",
                table: "finishing_records");

            migrationBuilder.DropIndex(
                name: "IX_excavation_records_ContractorId",
                table: "excavation_records");

            migrationBuilder.DropIndex(
                name: "IX_excavation_records_ProjectId_ContractorId",
                table: "excavation_records");

            migrationBuilder.DropIndex(
                name: "IX_concrete_records_ContractorId",
                table: "concrete_records");

            migrationBuilder.DropIndex(
                name: "IX_concrete_records_ProjectId_ContractorId",
                table: "concrete_records");

            migrationBuilder.DropColumn(
                name: "ContractorId",
                table: "steel_records");

            migrationBuilder.DropColumn(
                name: "ContractorId",
                table: "finishing_records");

            migrationBuilder.DropColumn(
                name: "ContractorId",
                table: "excavation_records");

            migrationBuilder.DropColumn(
                name: "ContractorId",
                table: "concrete_records");

            migrationBuilder.AlterColumn<string>(
                name: "ElementType",
                table: "concrete_records",
                type: "character varying(150)",
                maxLength: 150,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(150)",
                oldMaxLength: 150,
                oldNullable: true);
        }
    }
}
