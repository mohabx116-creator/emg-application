using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace EMG.Infrastructure.Db.Migrations
{
    /// <inheritdoc />
    public partial class ProjectCustodyTransfers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "custody_transfers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProjectId = table.Column<int>(type: "integer", nullable: false),
                    FromCustodianId = table.Column<int>(type: "integer", nullable: true),
                    ToCustodianId = table.Column<int>(type: "integer", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    TransferDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ShortfallEvidence = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_custody_transfers", x => x.Id);
                    table.CheckConstraint("ck_transfer_amount", "\"Amount\" > 0");
                    table.CheckConstraint("ck_transfer_currency", "\"Currency\" IN ('EGP','USD','EUR')");
                    table.CheckConstraint("ck_transfer_parties", "COALESCE(\"FromCustodianId\", 0) <> COALESCE(\"ToCustodianId\", 0)");
                    table.ForeignKey(
                        name: "FK_custody_transfers_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_custody_transfers_user_project_assignments_FromCustodianId_~",
                        columns: x => new { x.FromCustodianId, x.ProjectId },
                        principalTable: "user_project_assignments",
                        principalColumns: new[] { "UserId", "ProjectId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_custody_transfers_user_project_assignments_ToCustodianId_Pr~",
                        columns: x => new { x.ToCustodianId, x.ProjectId },
                        principalTable: "user_project_assignments",
                        principalColumns: new[] { "UserId", "ProjectId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_custody_transfers_users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_custody_transfers_CreatedByUserId",
                table: "custody_transfers",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_custody_transfers_FromCustodianId_ProjectId",
                table: "custody_transfers",
                columns: new[] { "FromCustodianId", "ProjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_custody_transfers_ProjectId_Currency_Reference",
                table: "custody_transfers",
                columns: new[] { "ProjectId", "Currency", "Reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_custody_transfers_ToCustodianId_ProjectId",
                table: "custody_transfers",
                columns: new[] { "ToCustodianId", "ProjectId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "custody_transfers");
        }
    }
}
