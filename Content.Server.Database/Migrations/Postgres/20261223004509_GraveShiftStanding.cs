using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class GraveShiftStanding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "gs_exam",
                columns: table => new
                {
                    gs_exam_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    player_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    passed = table.Column<bool>(type: "boolean", nullable: false),
                    passed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    passed_note = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    last_failed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gs_exam", x => x.gs_exam_id);
                    table.ForeignKey(
                        name: "FK_gs_exam_player_player_user_id",
                        column: x => x.player_user_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "gs_job_rounds",
                columns: table => new
                {
                    gs_job_rounds_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    player_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    job = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    rounds = table.Column<int>(type: "integer", nullable: false),
                    last_round_id = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gs_job_rounds", x => x.gs_job_rounds_id);
                    table.ForeignKey(
                        name: "FK_gs_job_rounds_player_player_user_id",
                        column: x => x.player_user_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "gs_standing",
                columns: table => new
                {
                    gs_standing_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    player_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    department = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    points = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gs_standing", x => x.gs_standing_id);
                    table.CheckConstraint("StandingPointsNotNegative", "points >= 0");
                    table.ForeignKey(
                        name: "FK_gs_standing_player_player_user_id",
                        column: x => x.player_user_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "gs_standing_change",
                columns: table => new
                {
                    gs_standing_change_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    receiver_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    department = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    amount = table.Column<int>(type: "integer", nullable: false),
                    set_value = table.Column<int>(type: "integer", nullable: true),
                    applied = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    antag = table.Column<bool>(type: "boolean", nullable: false),
                    author_antag = table.Column<bool>(type: "boolean", nullable: false),
                    related_id = table.Column<int>(type: "integer", nullable: true),
                    job_from = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    job_to = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    author_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    author_job = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    receiver_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    receiver_job = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    round_id = table.Column<int>(type: "integer", nullable: false),
                    issued_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gs_standing_change", x => x.gs_standing_change_id);
                    table.ForeignKey(
                        name: "FK_gs_standing_change_player_receiver_user_id",
                        column: x => x.receiver_user_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_gs_exam_player_user_id",
                table: "gs_exam",
                column: "player_user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_gs_job_rounds_player_user_id_job",
                table: "gs_job_rounds",
                columns: new[] { "player_user_id", "job" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_gs_standing_player_user_id_department",
                table: "gs_standing",
                columns: new[] { "player_user_id", "department" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_gs_standing_change_author_user_id_receiver_user_id_issued_at",
                table: "gs_standing_change",
                columns: new[] { "author_user_id", "receiver_user_id", "issued_at" });

            migrationBuilder.CreateIndex(
                name: "IX_gs_standing_change_receiver_user_id_department_gs_standing_~",
                table: "gs_standing_change",
                columns: new[] { "receiver_user_id", "department", "gs_standing_change_id" });

            migrationBuilder.CreateIndex(
                name: "IX_gs_standing_change_round_id_status",
                table: "gs_standing_change",
                columns: new[] { "round_id", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gs_exam");

            migrationBuilder.DropTable(
                name: "gs_job_rounds");

            migrationBuilder.DropTable(
                name: "gs_standing");

            migrationBuilder.DropTable(
                name: "gs_standing_change");
        }
    }
}
