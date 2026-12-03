using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace EMG.Infrastructure.Db.Migrations
{
    /// <inheritdoc />
    public partial class ProjectExecutionMonitoring : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "project_execution_cameras",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProjectId = table.Column<int>(type: "integer", nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ViewingUrl = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    LocationLabel = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    IsOwnerVisible = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_execution_cameras", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_execution_cameras_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_execution_sections",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProjectId = table.Column<int>(type: "integer", nullable: false),
                    SourceWorkCategoryId = table.Column<int>(type: "integer", nullable: true),
                    StableKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Classification = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    IsKnownScope = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_execution_sections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_execution_sections_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_execution_weight_configurations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProjectId = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_execution_weight_configurations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_execution_weight_configurations_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_execution_updates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProjectId = table.Column<int>(type: "integer", nullable: false),
                    SectionId = table.Column<int>(type: "integer", nullable: true),
                    Title = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: true),
                    Description = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                    ExternalVideoUrl = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CompletionPercentage = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    ExecutionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    AuthorId = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IsPublished = table.Column<bool>(type: "boolean", nullable: false),
                    AwaitingMedia = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    IsHidden = table.Column<bool>(type: "boolean", nullable: false),
                    HiddenByUserId = table.Column<int>(type: "integer", nullable: true),
                    HiddenAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    HiddenReason = table.Column<string>(type: "text", nullable: true),
                    ConcurrencyVersion = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_execution_updates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_execution_updates_project_execution_sections_Sectio~",
                        column: x => x.SectionId,
                        principalTable: "project_execution_sections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_execution_updates_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_project_execution_updates_users_AuthorId",
                        column: x => x.AuthorId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "project_execution_section_weights",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ConfigurationId = table.Column<int>(type: "integer", nullable: false),
                    SectionId = table.Column<int>(type: "integer", nullable: false),
                    RawWeight = table.Column<decimal>(type: "numeric(8,3)", precision: 8, scale: 3, nullable: false),
                    NormalizedWeight = table.Column<decimal>(type: "numeric(8,3)", precision: 8, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_execution_section_weights", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_execution_section_weights_project_execution_section~",
                        column: x => x.SectionId,
                        principalTable: "project_execution_sections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_execution_section_weights_project_execution_weight_~",
                        column: x => x.ConfigurationId,
                        principalTable: "project_execution_weight_configurations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "project_execution_progress_events",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProjectId = table.Column<int>(type: "integer", nullable: false),
                    SectionId = table.Column<int>(type: "integer", nullable: false),
                    PreviousPercentage = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    NewPercentage = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    AuthorId = table.Column<int>(type: "integer", nullable: false),
                    ExecutionDate = table.Column<DateOnly>(type: "date", nullable: false),
                    RecordedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RelatedUpdateId = table.Column<int>(type: "integer", nullable: true),
                    WeightConfigurationId = table.Column<int>(type: "integer", nullable: false),
                    CalculatedProjectProgress = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    AssessmentCoverage = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    IsCorrection = table.Column<bool>(type: "boolean", nullable: false),
                    CorrectionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_execution_progress_events", x => x.Id);
                    table.ForeignKey(
                        name: "FK_project_execution_progress_events_project_execution_section~",
                        column: x => x.SectionId,
                        principalTable: "project_execution_sections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_execution_progress_events_project_execution_updates~",
                        column: x => x.RelatedUpdateId,
                        principalTable: "project_execution_updates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_project_execution_progress_events_project_execution_weight_~",
                        column: x => x.WeightConfigurationId,
                        principalTable: "project_execution_weight_configurations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_project_execution_progress_events_projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_project_execution_cameras_ProjectId_IsActive",
                table: "project_execution_cameras",
                columns: new[] { "ProjectId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_project_execution_progress_events_ProjectId_SectionId_Recor~",
                table: "project_execution_progress_events",
                columns: new[] { "ProjectId", "SectionId", "RecordedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_project_execution_progress_events_RelatedUpdateId",
                table: "project_execution_progress_events",
                column: "RelatedUpdateId");

            migrationBuilder.CreateIndex(
                name: "IX_project_execution_progress_events_SectionId",
                table: "project_execution_progress_events",
                column: "SectionId");

            migrationBuilder.CreateIndex(
                name: "IX_project_execution_progress_events_WeightConfigurationId",
                table: "project_execution_progress_events",
                column: "WeightConfigurationId");

            migrationBuilder.CreateIndex(
                name: "IX_project_execution_section_weights_ConfigurationId_SectionId",
                table: "project_execution_section_weights",
                columns: new[] { "ConfigurationId", "SectionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_execution_section_weights_SectionId",
                table: "project_execution_section_weights",
                column: "SectionId");

            migrationBuilder.CreateIndex(
                name: "IX_project_execution_sections_ProjectId_SourceWorkCategoryId",
                table: "project_execution_sections",
                columns: new[] { "ProjectId", "SourceWorkCategoryId" },
                unique: true,
                filter: "\"SourceWorkCategoryId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_project_execution_sections_ProjectId_StableKey",
                table: "project_execution_sections",
                columns: new[] { "ProjectId", "StableKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_project_execution_updates_AuthorId",
                table: "project_execution_updates",
                column: "AuthorId");

            migrationBuilder.CreateIndex(
                name: "IX_project_execution_updates_ProjectId_IsHidden_ExecutionDate_~",
                table: "project_execution_updates",
                columns: new[] { "ProjectId", "IsHidden", "ExecutionDate", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_project_execution_updates_SectionId",
                table: "project_execution_updates",
                column: "SectionId");

            migrationBuilder.CreateIndex(
                name: "IX_project_execution_weight_configurations_ProjectId_Version",
                table: "project_execution_weight_configurations",
                columns: new[] { "ProjectId", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "project_execution_cameras");

            migrationBuilder.DropTable(
                name: "project_execution_progress_events");

            migrationBuilder.DropTable(
                name: "project_execution_section_weights");

            migrationBuilder.DropTable(
                name: "project_execution_updates");

            migrationBuilder.DropTable(
                name: "project_execution_weight_configurations");

            migrationBuilder.DropTable(
                name: "project_execution_sections");
        }
    }
}
