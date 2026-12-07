using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace EMG.Infrastructure.Db.Migrations
{
    /// <inheritdoc />
    public partial class SupplierMaterialReservations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReservationId",
                table: "supplier_supplies",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "supplier_material_reservations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SupplierId = table.Column<int>(type: "integer", nullable: false),
                    ProjectId = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    ReservationNumber = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Mode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    BusinessDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AgreementReference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    MaterialName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Unit = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    OriginalFundedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    RemainingFundedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ReservedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    ReceivedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    FixedUnitPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    FundingPaymentId = table.Column<int>(type: "integer", nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    ApprovedByUserId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_material_reservations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_supplier_material_reservations_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_supplier_material_reservations_suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalTable: "suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "supplier_material_reservation_deliveries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReservationId = table.Column<int>(type: "integer", nullable: false),
                    SupplierSupplyId = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_material_reservation_deliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_supplier_material_reservation_deliveries_supplier_material_~",
                        column: x => x.ReservationId,
                        principalTable: "supplier_material_reservations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_supplier_material_reservation_deliveries_supplier_supplies_~",
                        column: x => x.SupplierSupplyId,
                        principalTable: "supplier_supplies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_material_reservation_events",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ReservationId = table.Column<int>(type: "integer", nullable: false),
                    EventType = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Reference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_material_reservation_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_supplier_material_reservation_events_supplier_material_rese~",
                        column: x => x.ReservationId,
                        principalTable: "supplier_material_reservations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_supplier_supplies_ReservationId",
                table: "supplier_supplies",
                column: "ReservationId");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_material_reservation_deliveries_ReservationId",
                table: "supplier_material_reservation_deliveries",
                column: "ReservationId");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_material_reservation_deliveries_SupplierSupplyId",
                table: "supplier_material_reservation_deliveries",
                column: "SupplierSupplyId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplier_material_reservation_events_ReservationId",
                table: "supplier_material_reservation_events",
                column: "ReservationId");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_material_reservations_ProjectId",
                table: "supplier_material_reservations",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_material_reservations_SupplierId_ProjectId_Reserva~",
                table: "supplier_material_reservations",
                columns: new[] { "SupplierId", "ProjectId", "ReservationNumber" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_supplier_supplies_supplier_material_reservations_Reservatio~",
                table: "supplier_supplies",
                column: "ReservationId",
                principalTable: "supplier_material_reservations",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_supplier_supplies_supplier_material_reservations_Reservatio~",
                table: "supplier_supplies");

            migrationBuilder.DropTable(
                name: "supplier_material_reservation_deliveries");

            migrationBuilder.DropTable(
                name: "supplier_material_reservation_events");

            migrationBuilder.DropTable(
                name: "supplier_material_reservations");

            migrationBuilder.DropIndex(
                name: "IX_supplier_supplies_ReservationId",
                table: "supplier_supplies");

            migrationBuilder.DropColumn(
                name: "ReservationId",
                table: "supplier_supplies");
        }
    }
}
