// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class GraveShiftDiscordStanding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "gs_discord_role_post",
                columns: table => new
                {
                    player_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    role_key = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    posted_at = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gs_discord_role_post", x => new { x.player_id, x.role_key });
                    table.ForeignKey(
                        name: "FK_gs_discord_role_post_player_player_id1",
                        column: x => x.player_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "gs_discord_settings",
                columns: table => new
                {
                    discord_id = table.Column<ulong>(type: "INTEGER", nullable: false),
                    notify_standing = table.Column<bool>(type: "INTEGER", nullable: false),
                    notify_ban_end = table.Column<bool>(type: "INTEGER", nullable: false),
                    offered_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ban_end_checked_at = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gs_discord_settings", x => x.discord_id);
                    table.ForeignKey(
                        name: "FK_gs_discord_settings_rmc_discord_accounts_discord_id",
                        column: x => x.discord_id,
                        principalTable: "rmc_discord_accounts",
                        principalColumn: "rmc_discord_accounts_id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gs_discord_role_post");

            migrationBuilder.DropTable(
                name: "gs_discord_settings");
        }
    }
}
