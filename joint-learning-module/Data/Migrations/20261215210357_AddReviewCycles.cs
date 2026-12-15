using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewCycles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_assignments_id_course_id",
                table: "assignments",
                columns: new[] { "id", "course_id" });

            migrationBuilder.CreateTable(
                name: "review_cycles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    assignment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    course_id = table.Column<Guid>(type: "uuid", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    submission_due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    review_due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    rework_due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_cycles", x => x.id);
                    table.ForeignKey(
                        name: "FK_review_cycles_assignments_assignment_id_course_id",
                        columns: x => new { x.assignment_id, x.course_id },
                        principalTable: "assignments",
                        principalColumns: new[] { "id", "course_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_review_cycles_courses_course_id",
                        column: x => x.course_id,
                        principalTable: "courses",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_review_cycles_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "review_criteria",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cycle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_criteria", x => x.id);
                    table.CheckConstraint("ck_criterion_position", "position BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_review_criteria_review_cycles_cycle_id",
                        column: x => x.cycle_id,
                        principalTable: "review_cycles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_review_criteria_cycle_id_position",
                table: "review_criteria",
                columns: new[] { "cycle_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_review_cycles_assignment_id",
                table: "review_cycles",
                column: "assignment_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_review_cycles_assignment_id_course_id",
                table: "review_cycles",
                columns: new[] { "assignment_id", "course_id" });

            migrationBuilder.CreateIndex(
                name: "IX_review_cycles_course_id",
                table: "review_cycles",
                column: "course_id");

            migrationBuilder.CreateIndex(
                name: "IX_review_cycles_created_by",
                table: "review_cycles",
                column: "created_by");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "review_criteria");

            migrationBuilder.DropTable(
                name: "review_cycles");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_assignments_id_course_id",
                table: "assignments");
        }
    }
}
