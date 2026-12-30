// SPDX-License-Identifier: AGPL-3.0-or-later

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class GraveShiftStandingExams : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_gs_exam_player_user_id",
                table: "gs_exam");

            // Rows stored before there were several exams are command exam rows.
            migrationBuilder.AddColumn<string>(
                name: "exam",
                table: "gs_exam",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "Default");

            migrationBuilder.CreateIndex(
                name: "IX_gs_exam_player_user_id_exam",
                table: "gs_exam",
                columns: new[] { "player_user_id", "exam" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The old table holds the command exam only, one row per account.
            migrationBuilder.Sql("DELETE FROM gs_exam WHERE exam <> 'Default';");

            migrationBuilder.DropIndex(
                name: "IX_gs_exam_player_user_id_exam",
                table: "gs_exam");

            migrationBuilder.DropColumn(
                name: "exam",
                table: "gs_exam");

            migrationBuilder.CreateIndex(
                name: "IX_gs_exam_player_user_id",
                table: "gs_exam",
                column: "player_user_id",
                unique: true);
        }
    }
}
