using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewCompletions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_reviewer_assignments_id_review_entry_id",
                table: "reviewer_assignments",
                columns: new[] { "id", "review_entry_id" });

            migrationBuilder.CreateTable(
                name: "review_completions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    review_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reviewer_assignment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    no_remarks = table.Column<bool>(type: "boolean", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_completions", x => x.id);
                    table.ForeignKey(
                        name: "FK_review_completions_reviewer_assignments_reviewer_assignment~",
                        columns: x => new { x.reviewer_assignment_id, x.review_entry_id },
                        principalTable: "reviewer_assignments",
                        principalColumns: new[] { "id", "review_entry_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_review_completions_work_versions_work_version_id_review_ent~",
                        columns: x => new { x.work_version_id, x.review_entry_id },
                        principalTable: "work_versions",
                        principalColumns: new[] { "id", "review_entry_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_review_completions_reviewer_assignment_id_review_entry_id",
                table: "review_completions",
                columns: new[] { "reviewer_assignment_id", "review_entry_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_review_completions_work_version_id_review_entry_id",
                table: "review_completions",
                columns: new[] { "work_version_id", "review_entry_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "review_completions");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_reviewer_assignments_id_review_entry_id",
                table: "reviewer_assignments");
        }
    }
}
