using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRemarks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "remark_count",
                table: "review_completions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_review_entries_id_cycle_id",
                table: "review_entries",
                columns: new[] { "id", "cycle_id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_review_criteria_id_cycle_id",
                table: "review_criteria",
                columns: new[] { "id", "cycle_id" });

            migrationBuilder.CreateTable(
                name: "remarks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cycle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    review_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reviewer_assignment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    work_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    criterion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_id = table.Column<Guid>(type: "uuid", nullable: false),
                    problem = table.Column<string>(type: "text", nullable: false),
                    justification = table.Column<string>(type: "text", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    idempotency_key = table.Column<Guid>(type: "uuid", nullable: false),
                    expected_version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_remarks", x => x.id);
                    table.ForeignKey(
                        name: "FK_remarks_review_criteria_criterion_id_cycle_id",
                        columns: x => new { x.criterion_id, x.cycle_id },
                        principalTable: "review_criteria",
                        principalColumns: new[] { "id", "cycle_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_remarks_review_entries_review_entry_id_cycle_id",
                        columns: x => new { x.review_entry_id, x.cycle_id },
                        principalTable: "review_entries",
                        principalColumns: new[] { "id", "cycle_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_remarks_reviewer_assignments_reviewer_assignment_id_review_~",
                        columns: x => new { x.reviewer_assignment_id, x.review_entry_id },
                        principalTable: "reviewer_assignments",
                        principalColumns: new[] { "id", "review_entry_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_remarks_users_author_id",
                        column: x => x.author_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_remarks_work_versions_work_version_id_review_entry_id",
                        columns: x => new { x.work_version_id, x.review_entry_id },
                        principalTable: "work_versions",
                        principalColumns: new[] { "id", "review_entry_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_remarks_author_id_idempotency_key",
                table: "remarks",
                columns: new[] { "author_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_remarks_criterion_id_cycle_id",
                table: "remarks",
                columns: new[] { "criterion_id", "cycle_id" });

            migrationBuilder.CreateIndex(
                name: "IX_remarks_review_entry_id_cycle_id",
                table: "remarks",
                columns: new[] { "review_entry_id", "cycle_id" });

            migrationBuilder.CreateIndex(
                name: "IX_remarks_reviewer_assignment_id_review_entry_id",
                table: "remarks",
                columns: new[] { "reviewer_assignment_id", "review_entry_id" });

            migrationBuilder.CreateIndex(
                name: "IX_remarks_work_version_id_review_entry_id",
                table: "remarks",
                columns: new[] { "work_version_id", "review_entry_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "remarks");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_review_entries_id_cycle_id",
                table: "review_entries");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_review_criteria_id_cycle_id",
                table: "review_criteria");

            migrationBuilder.DropColumn(
                name: "remark_count",
                table: "review_completions");
        }
    }
}
