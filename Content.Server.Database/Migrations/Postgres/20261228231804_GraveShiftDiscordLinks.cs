// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class GraveShiftDiscordLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_rmc_linked_accounts_discord_id",
                table: "rmc_linked_accounts");

            migrationBuilder.AddColumn<Guid>(
                name: "added_by",
                table: "rmc_linked_accounts_logs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reason",
                table: "rmc_linked_accounts_logs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "unlink_reason",
                table: "rmc_linked_accounts_logs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "unlinked_at",
                table: "rmc_linked_accounts_logs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "unlinked_by",
                table: "rmc_linked_accounts_logs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "was_main",
                table: "rmc_linked_accounts_logs",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_main",
                table: "rmc_linked_accounts",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "linked_at",
                table: "rmc_linked_accounts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "linked_by",
                table: "rmc_linked_accounts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reason",
                table: "rmc_linked_accounts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "rights_confirmed_at",
                table: "rmc_linked_accounts",
                type: "timestamp with time zone",
                nullable: true);

            // Nobody is told now about a link that they have had for long.
            migrationBuilder.AddColumn<bool>(
                name: "owner_told",
                table: "rmc_linked_accounts",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "erase_requested_at",
                table: "rmc_discord_accounts",
                type: "timestamp with time zone",
                nullable: true);

            // Until now a Discord account could have only one link, so every link and every link in the history was the main one ("defaultValue: true").
            // A link is as old as its newest entry in the history. Without an entry its date is not known.
            migrationBuilder.Sql("""
                UPDATE rmc_linked_accounts SET linked_at = (
                    SELECT MAX(l."at") FROM rmc_linked_accounts_logs l
                    WHERE l.player_id = rmc_linked_accounts.player_id AND l.discord_id = rmc_linked_accounts.discord_id);
                """);

            // Entries of links that are gone, and older entries of links that were made again. Nobody wrote down when they ended, so the only
            // known date stands in for it: an entry without an end counts as a link that lasts. The empty number says that nobody knows
            // who ended it. Without a name it would count as the player, who would then have to wait before unlinking.
            migrationBuilder.Sql("""
                UPDATE rmc_linked_accounts_logs SET unlinked_at = "at", unlinked_by = '00000000-0000-0000-0000-000000000000'
                WHERE NOT EXISTS (
                    SELECT 1 FROM rmc_linked_accounts a
                    WHERE a.player_id = rmc_linked_accounts_logs.player_id AND a.discord_id = rmc_linked_accounts_logs.discord_id)
                OR EXISTS (
                    SELECT 1 FROM rmc_linked_accounts_logs n
                    WHERE n.player_id = rmc_linked_accounts_logs.player_id AND n.discord_id = rmc_linked_accounts_logs.discord_id
                    AND (n."at" > rmc_linked_accounts_logs."at"
                        OR (n."at" = rmc_linked_accounts_logs."at" AND n.rmc_linked_accounts_logs_id > rmc_linked_accounts_logs.rmc_linked_accounts_logs_id)));
                """);

            // Links without an entry get one with the date of today, as an entry must have a date.
            migrationBuilder.Sql("""
                INSERT INTO rmc_linked_accounts_logs (player_id, discord_id, "at", was_main)
                SELECT a.player_id, a.discord_id, CURRENT_TIMESTAMP, TRUE FROM rmc_linked_accounts a
                WHERE NOT EXISTS (
                    SELECT 1 FROM rmc_linked_accounts_logs l WHERE l.player_id = a.player_id AND l.discord_id = a.discord_id);
                """);

            migrationBuilder.CreateTable(
                name: "gs_discord_message",
                columns: table => new
                {
                    gs_discord_message_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    guild_id = table.Column<decimal>(type: "numeric(20,0)", nullable: false),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    channel_id = table.Column<decimal>(type: "numeric(20,0)", nullable: false),
                    message_id = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                    thread_id = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                    round_id = table.Column<int>(type: "integer", nullable: true),
                    state = table.Column<int>(type: "integer", nullable: false),
                    pinged = table.Column<bool>(type: "boolean", nullable: false),
                    last_handled_id = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gs_discord_message", x => x.gs_discord_message_id);
                });

            migrationBuilder.CreateTable(
                name: "gs_discord_role",
                columns: table => new
                {
                    guild_id = table.Column<decimal>(type: "numeric(20,0)", nullable: false),
                    key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    role_id = table.Column<decimal>(type: "numeric(20,0)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gs_discord_role", x => new { x.guild_id, x.key });
                });

            migrationBuilder.CreateTable(
                name: "gs_link_reward",
                columns: table => new
                {
                    player_id = table.Column<Guid>(type: "uuid", nullable: false),
                    discord_id = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                    given_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gs_link_reward", x => x.player_id);
                    table.ForeignKey(
                        name: "FK_gs_link_reward_player_player_id1",
                        column: x => x.player_id,
                        principalTable: "player",
                        principalColumn: "user_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_rmc_linked_accounts_discord_id",
                table: "rmc_linked_accounts",
                column: "discord_id");

            migrationBuilder.CreateIndex(
                name: "IX_rmc_linked_accounts_one_main",
                table: "rmc_linked_accounts",
                column: "discord_id",
                unique: true,
                filter: "is_main");

            migrationBuilder.CreateIndex(
                name: "IX_gs_discord_message_guild_id_kind_key",
                table: "gs_discord_message",
                columns: new[] { "guild_id", "kind", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_gs_discord_message_thread_id",
                table: "gs_discord_message",
                column: "thread_id");

            migrationBuilder.CreateIndex(
                name: "IX_gs_link_reward_discord_id",
                table: "gs_link_reward",
                column: "discord_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The old index allows one link for each Discord account, so the additional accounts lose theirs. Their history stays.
            migrationBuilder.Sql("DELETE FROM rmc_linked_accounts WHERE NOT is_main;");

            migrationBuilder.DropTable(
                name: "gs_discord_message");

            migrationBuilder.DropTable(
                name: "gs_discord_role");

            migrationBuilder.DropTable(
                name: "gs_link_reward");

            migrationBuilder.DropIndex(
                name: "IX_rmc_linked_accounts_discord_id",
                table: "rmc_linked_accounts");

            migrationBuilder.DropIndex(
                name: "IX_rmc_linked_accounts_one_main",
                table: "rmc_linked_accounts");

            migrationBuilder.DropColumn(
                name: "added_by",
                table: "rmc_linked_accounts_logs");

            migrationBuilder.DropColumn(
                name: "reason",
                table: "rmc_linked_accounts_logs");

            migrationBuilder.DropColumn(
                name: "unlink_reason",
                table: "rmc_linked_accounts_logs");

            migrationBuilder.DropColumn(
                name: "unlinked_at",
                table: "rmc_linked_accounts_logs");

            migrationBuilder.DropColumn(
                name: "unlinked_by",
                table: "rmc_linked_accounts_logs");

            migrationBuilder.DropColumn(
                name: "was_main",
                table: "rmc_linked_accounts_logs");

            migrationBuilder.DropColumn(
                name: "is_main",
                table: "rmc_linked_accounts");

            migrationBuilder.DropColumn(
                name: "linked_at",
                table: "rmc_linked_accounts");

            migrationBuilder.DropColumn(
                name: "linked_by",
                table: "rmc_linked_accounts");

            migrationBuilder.DropColumn(
                name: "reason",
                table: "rmc_linked_accounts");

            migrationBuilder.DropColumn(
                name: "owner_told",
                table: "rmc_linked_accounts");

            migrationBuilder.DropColumn(
                name: "rights_confirmed_at",
                table: "rmc_linked_accounts");

            migrationBuilder.DropColumn(
                name: "erase_requested_at",
                table: "rmc_discord_accounts");

            migrationBuilder.CreateIndex(
                name: "IX_rmc_linked_accounts_discord_id",
                table: "rmc_linked_accounts",
                column: "discord_id",
                unique: true);
        }
    }
}
