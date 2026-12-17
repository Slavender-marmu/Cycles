using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BicycleRacing.Database.Migrations
{
    /// <inheritdoc />
    public partial class RaceFinalization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PublishAtUtc",
                table: "Races",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RegistrationEndsUtc",
                table: "Races",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RegistrationStartsUtc",
                table: "Races",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RequestApproval",
                table: "Races",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PublishAtUtc",
                table: "Races");

            migrationBuilder.DropColumn(
                name: "RegistrationEndsUtc",
                table: "Races");

            migrationBuilder.DropColumn(
                name: "RegistrationStartsUtc",
                table: "Races");

            migrationBuilder.DropColumn(
                name: "RequestApproval",
                table: "Races");
        }
    }
}
