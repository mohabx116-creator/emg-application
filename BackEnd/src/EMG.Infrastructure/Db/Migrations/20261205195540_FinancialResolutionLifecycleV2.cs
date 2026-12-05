using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace EMG.Infrastructure.Db.Migrations
{
    /// <inheritdoc />
    public partial class FinancialResolutionLifecycleV2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "financial_resolutions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    OriginalPaymentEntityType = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    OriginalPaymentEntityId = table.Column<int>(type: "integer", nullable: false),
                    ProjectId = table.Column<int>(type: "integer", nullable: false),
                    PartyType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    PartyId = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ResolutionType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    RemainingAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    RecipientType = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ReceivingCustodianId = table.Column<int>(type: "integer", nullable: true),
                    TargetEntityType = table.Column<string>(type: "text", nullable: true),
                    TargetEntityId = table.Column<int>(type: "integer", nullable: true),
                    Reference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Evidence = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ResolutionDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_financial_resolutions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_financial_resolutions_OriginalPaymentEntityType_OriginalPay~",
                table: "financial_resolutions",
                columns: new[] { "OriginalPaymentEntityType", "OriginalPaymentEntityId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_financial_resolutions_ProjectId_PartyType_PartyId_Currency_~",
                table: "financial_resolutions",
                columns: new[] { "ProjectId", "PartyType", "PartyId", "Currency", "ResolutionType" });

            migrationBuilder.CreateIndex(
                name: "IX_financial_resolutions_Reference_ProjectId_Currency",
                table: "financial_resolutions",
                columns: new[] { "Reference", "ProjectId", "Currency" },
                unique: true,
                filter: "\"Reference\" IS NOT NULL AND \"Status\" <> 'ملغى'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "financial_resolutions");

        }
    }
}
