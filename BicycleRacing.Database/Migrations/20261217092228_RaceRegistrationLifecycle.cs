using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BicycleRacing.Database.Migrations
{
    /// <inheritdoc />
    public partial class RaceRegistrationLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<long>(
                name: "Time",
                table: "Scores",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AlterColumn<int>(
                name: "Placement",
                table: "Scores",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "Outcome",
                table: "Scores",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "ArchivedClubRace",
                table: "Races",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Capacity",
                table: "Races",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PreliminaryAtUtc",
                table: "Races",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RegisteredAtUtc",
                table: "RaceParticipants",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "RaceParticipants",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Outcome",
                table: "Scores");

            migrationBuilder.DropColumn(
                name: "ArchivedClubRace",
                table: "Races");

            migrationBuilder.DropColumn(
                name: "Capacity",
                table: "Races");

            migrationBuilder.DropColumn(
                name: "PreliminaryAtUtc",
                table: "Races");

            migrationBuilder.DropColumn(
                name: "RegisteredAtUtc",
                table: "RaceParticipants");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "RaceParticipants");

            migrationBuilder.AlterColumn<long>(
                name: "Time",
                table: "Scores",
                type: "bigint",
                nullable: false,
                defaultValue: 0L,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "Placement",
                table: "Scores",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
