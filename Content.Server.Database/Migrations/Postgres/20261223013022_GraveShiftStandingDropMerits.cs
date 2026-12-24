using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class GraveShiftStandingDropMerits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gs_merit_entry");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "gs_merit_entry",
                columns: table => new
                {
                    gs_merit_entry_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    receiver_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<int>(type: "integer", nullable: false),
                    department = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    giver_job = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    giver_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    giver_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    issued_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    reason_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    receiver_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    round_id = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gs_merit_entry", x => x.gs_merit_entry_id);
                    table.ForeignKey(
                        name: "FK_gs_merit_entry_player_receiver_user_id",
                        column: x => x.receiver_user_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_gs_merit_entry_giver_user_id_issued_at",
                table: "gs_merit_entry",
                columns: new[] { "giver_user_id", "issued_at" });

            migrationBuilder.CreateIndex(
                name: "IX_gs_merit_entry_receiver_user_id",
                table: "gs_merit_entry",
                column: "receiver_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_gs_merit_entry_round_id_status",
                table: "gs_merit_entry",
                columns: new[] { "round_id", "status" });
        }
    }
}
