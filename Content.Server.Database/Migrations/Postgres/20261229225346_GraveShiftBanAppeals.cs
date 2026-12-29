// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class GraveShiftBanAppeals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "gs_ban_appeal",
                columns: table => new
                {
                    gs_ban_appeal_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ban_id = table.Column<int>(type: "integer", nullable: false),
                    by_connection = table.Column<bool>(type: "boolean", nullable: false),
                    player_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    player_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    discord_id = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                    guild_id = table.Column<decimal>(type: "numeric(20,0)", nullable: false),
                    what_happened = table.Column<string>(type: "text", nullable: false),
                    why_lift = table.Column<string>(type: "text", nullable: false),
                    what_changes = table.Column<string>(type: "text", nullable: false),
                    other_accounts = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    wait_for_round = table.Column<int>(type: "integer", nullable: true),
                    forum_thread_id = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                    staff_message_id = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                    staff_thread_id = table.Column<decimal>(type: "numeric(20,0)", nullable: true),
                    public_reason = table.Column<string>(type: "text", nullable: true),
                    post_removed = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    decided_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decision_reason = table.Column<string>(type: "text", nullable: true),
                    old_expiration = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    new_expiration = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    applied_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    retry_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    never_again = table.Column<bool>(type: "boolean", nullable: false),
                    allowed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    allowed_by = table.Column<Guid>(type: "uuid", nullable: true),
                    allowed_reason = table.Column<string>(type: "text", nullable: true),
                    finished_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gs_ban_appeal", x => x.gs_ban_appeal_id);
                    table.ForeignKey(
                        name: "FK_gs_ban_appeal_ban_ban_id",
                        column: x => x.ban_id,
                        principalTable: "ban",
                        principalColumn: "ban_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_gs_ban_appeal_ban_id_by_connection",
                table: "gs_ban_appeal",
                columns: new[] { "ban_id", "by_connection" },
                unique: true,
                filter: "status = 0");

            migrationBuilder.CreateIndex(
                name: "IX_gs_ban_appeal_discord_id",
                table: "gs_ban_appeal",
                column: "discord_id");

            migrationBuilder.CreateIndex(
                name: "IX_gs_ban_appeal_forum_thread_id",
                table: "gs_ban_appeal",
                column: "forum_thread_id");

            migrationBuilder.CreateIndex(
                name: "IX_gs_ban_appeal_staff_thread_id",
                table: "gs_ban_appeal",
                column: "staff_thread_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gs_ban_appeal");
        }
    }
}
