using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCorrectionAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_remarks_id_review_entry_id",
                table: "remarks",
                columns: new[] { "id", "review_entry_id" });

            migrationBuilder.CreateTable(
                name: "correction_attempts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    remark_id = table.Column<Guid>(type: "uuid", nullable: false),
                    review_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    location = table.Column<string>(type: "text", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    expected_version = table.Column<int>(type: "integer", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    reviewer_assignment_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    return_reason = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_correction_attempts", x => x.id);
                    table.ForeignKey(
                        name: "FK_correction_attempts_remarks_remark_id_review_entry_id",
                        columns: x => new { x.remark_id, x.review_entry_id },
                        principalTable: "remarks",
                        principalColumns: new[] { "id", "review_entry_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_correction_attempts_reviewer_assignments_reviewer_assignmen~",
                        columns: x => new { x.reviewer_assignment_id, x.review_entry_id },
                        principalTable: "reviewer_assignments",
                        principalColumns: new[] { "id", "review_entry_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_correction_attempts_users_author_id",
                        column: x => x.author_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_correction_attempts_work_versions_work_version_id_review_en~",
                        columns: x => new { x.work_version_id, x.review_entry_id },
                        principalTable: "work_versions",
                        principalColumns: new[] { "id", "review_entry_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_correction_attempts_author_id_idempotency_key",
                table: "correction_attempts",
                columns: new[] { "author_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_correction_attempts_remark_id",
                table: "correction_attempts",
                column: "remark_id",
                unique: true,
                filter: "state = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_correction_attempts_remark_id_review_entry_id",
                table: "correction_attempts",
                columns: new[] { "remark_id", "review_entry_id" });

            migrationBuilder.CreateIndex(
                name: "IX_correction_attempts_reviewer_assignment_id_review_entry_id",
                table: "correction_attempts",
                columns: new[] { "reviewer_assignment_id", "review_entry_id" });

            migrationBuilder.CreateIndex(
                name: "IX_correction_attempts_work_version_id_review_entry_id",
                table: "correction_attempts",
                columns: new[] { "work_version_id", "review_entry_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "correction_attempts");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_remarks_id_review_entry_id",
                table: "remarks");
        }
    }
}
