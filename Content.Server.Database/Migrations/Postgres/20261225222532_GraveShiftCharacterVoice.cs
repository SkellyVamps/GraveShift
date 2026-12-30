// SPDX-License-Identifier: AGPL-3.0-or-later

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class GraveShiftCharacterVoice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<float>(
                name: "voice_breathiness",
                table: "profile",
                type: "real",
                nullable: false,
                defaultValue: 0f);

            migrationBuilder.AddColumn<float>(
                name: "voice_brightness",
                table: "profile",
                type: "real",
                nullable: false,
                defaultValue: 0f);

            migrationBuilder.AddColumn<float>(
                name: "voice_formant",
                table: "profile",
                type: "real",
                nullable: false,
                defaultValue: 0f);

            migrationBuilder.AddColumn<float>(
                name: "voice_nasality",
                table: "profile",
                type: "real",
                nullable: false,
                defaultValue: 0f);

            migrationBuilder.AddColumn<float>(
                name: "voice_pitch",
                table: "profile",
                type: "real",
                nullable: false,
                defaultValue: 0f);

            migrationBuilder.AddColumn<float>(
                name: "voice_roughness",
                table: "profile",
                type: "real",
                nullable: false,
                defaultValue: 0f);

            migrationBuilder.AddColumn<bool>(
                name: "voice_species_effect",
                table: "profile",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<float>(
                name: "voice_tremble",
                table: "profile",
                type: "real",
                nullable: false,
                defaultValue: 0f);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "voice_breathiness",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voice_brightness",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voice_formant",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voice_nasality",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voice_pitch",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voice_roughness",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voice_species_effect",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "voice_tremble",
                table: "profile");
        }
    }
}
