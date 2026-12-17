using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewExceptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "review_exceptions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cycle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    review_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_type = table.Column<string>(type: "text", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    remark_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_exceptions", x => x.id);
                    table.CheckConstraint("ck_review_exception_target", "(target_type IN ('Work', 'Review') AND target_id = review_entry_id AND remark_id IS NULL) OR (target_type = 'Remark' AND remark_id IS NOT NULL AND target_id = remark_id)");
                    table.ForeignKey(
                        name: "FK_review_exceptions_remarks_remark_id_review_entry_id",
                        columns: x => new { x.remark_id, x.review_entry_id },
                        principalTable: "remarks",
                        principalColumns: new[] { "id", "review_entry_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_review_exceptions_review_entries_review_entry_id_cycle_id",
                        columns: x => new { x.review_entry_id, x.cycle_id },
                        principalTable: "review_entries",
                        principalColumns: new[] { "id", "cycle_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_review_exceptions_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_review_exceptions_created_by",
                table: "review_exceptions",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_review_exceptions_cycle_id_target_type_target_id",
                table: "review_exceptions",
                columns: new[] { "cycle_id", "target_type", "target_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_review_exceptions_remark_id_review_entry_id",
                table: "review_exceptions",
                columns: new[] { "remark_id", "review_entry_id" });

            migrationBuilder.CreateIndex(
                name: "IX_review_exceptions_review_entry_id_cycle_id",
                table: "review_exceptions",
                columns: new[] { "review_entry_id", "cycle_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "review_exceptions");
        }
    }
}
