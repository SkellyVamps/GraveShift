// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class GraveShiftDiscordAhelp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "gs_ahelp_outbox",
                columns: table => new
                {
                    gs_ahelp_outbox_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    player_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    thread_kind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    text = table.Column<string>(type: "TEXT", nullable: false),
                    unanswered = table.Column<bool>(type: "INTEGER", nullable: false),
                    round_id = table.Column<int>(type: "INTEGER", nullable: false),
                    created_at = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gs_ahelp_outbox", x => x.gs_ahelp_outbox_id);
                });

            migrationBuilder.CreateTable(
                name: "gs_ahelp_pending",
                columns: table => new
                {
                    gs_ahelp_pending_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    player_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    sender_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    sender_name = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    sender_title = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    sender_color = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    from_discord = table.Column<bool>(type: "INTEGER", nullable: false),
                    message = table.Column<string>(type: "TEXT", nullable: false),
                    sent_at = table.Column<DateTime>(type: "TEXT", nullable: false),
                    round_id = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gs_ahelp_pending", x => x.gs_ahelp_pending_id);
                    table.ForeignKey(
                        name: "FK_gs_ahelp_pending_player_player_id",
                        column: x => x.player_user_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_gs_ahelp_outbox_created_at",
                table: "gs_ahelp_outbox",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "IX_gs_ahelp_pending_player_user_id",
                table: "gs_ahelp_pending",
                column: "player_user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gs_ahelp_outbox");

            migrationBuilder.DropTable(
                name: "gs_ahelp_pending");
        }
    }
}
