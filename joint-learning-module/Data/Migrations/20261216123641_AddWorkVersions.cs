using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Data.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "review_version_id",
                table: "review_entries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_artifacts_id_review_entry_id",
                table: "artifacts",
                columns: new[] { "id", "review_entry_id" });

            migrationBuilder.CreateTable(
                name: "work_versions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    review_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    artifact_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    expected_version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_work_versions", x => x.id);
                    table.UniqueConstraint("AK_work_versions_id_review_entry_id", x => new { x.id, x.review_entry_id });
                    table.CheckConstraint("ck_work_version_number", "number > 0");
                    table.ForeignKey(
                        name: "FK_work_versions_artifacts_artifact_id_review_entry_id",
                        columns: x => new { x.artifact_id, x.review_entry_id },
                        principalTable: "artifacts",
                        principalColumns: new[] { "id", "review_entry_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_work_versions_review_entries_review_entry_id",
                        column: x => x.review_entry_id,
                        principalTable: "review_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_work_versions_users_author_id",
                        column: x => x.author_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_review_entries_review_version_id_id",
                table: "review_entries",
                columns: new[] { "review_version_id", "id" });

            migrationBuilder.CreateIndex(
                name: "IX_work_versions_artifact_id_review_entry_id",
                table: "work_versions",
                columns: new[] { "artifact_id", "review_entry_id" });

            migrationBuilder.CreateIndex(
                name: "IX_work_versions_author_id_idempotency_key",
                table: "work_versions",
                columns: new[] { "author_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_work_versions_review_entry_id_number",
                table: "work_versions",
                columns: new[] { "review_entry_id", "number" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_review_entries_work_versions_review_version_id_id",
                table: "review_entries",
                columns: new[] { "review_version_id", "id" },
                principalTable: "work_versions",
                principalColumns: new[] { "id", "review_entry_id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_review_entries_work_versions_review_version_id_id",
                table: "review_entries");

            migrationBuilder.DropTable(
                name: "work_versions");

            migrationBuilder.DropIndex(
                name: "IX_review_entries_review_version_id_id",
                table: "review_entries");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_artifacts_id_review_entry_id",
                table: "artifacts");

            migrationBuilder.DropColumn(
                name: "review_version_id",
                table: "review_entries");
        }
    }
}
