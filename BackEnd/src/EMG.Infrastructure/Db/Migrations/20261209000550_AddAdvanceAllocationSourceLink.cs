using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EMG.Infrastructure.Db.Migrations
{
    /// <inheritdoc />
    public partial class AddAdvanceAllocationSourceLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SourceEntityId",
                table: "advance_allocations",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceEntityType",
                table: "advance_allocations",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_advance_allocations_SourceEntityType_SourceEntityId",
                table: "advance_allocations",
                columns: new[] { "SourceEntityType", "SourceEntityId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_advance_allocations_SourceEntityType_SourceEntityId",
                table: "advance_allocations");

            migrationBuilder.DropColumn(
                name: "SourceEntityId",
                table: "advance_allocations");

            migrationBuilder.DropColumn(
                name: "SourceEntityType",
                table: "advance_allocations");
        }
    }
}
