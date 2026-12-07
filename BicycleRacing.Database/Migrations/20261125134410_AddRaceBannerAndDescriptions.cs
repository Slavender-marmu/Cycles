using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BicycleRacing.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddRaceBannerAndDescriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "WhatDescription",
                table: "Races",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WhenDescription",
                table: "Races",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WhereDescription",
                table: "Races",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WhoDescription",
                table: "Races",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RaceBanners",
                columns: table => new
                {
                    RaceId = table.Column<int>(type: "int", nullable: false),
                    Data = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RaceBanners", x => x.RaceId);
                    table.ForeignKey(
                        name: "FK_RaceBanners_Races_RaceId",
                        column: x => x.RaceId,
                        principalTable: "Races",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RaceBanners");

            migrationBuilder.DropColumn(
                name: "WhatDescription",
                table: "Races");

            migrationBuilder.DropColumn(
                name: "WhenDescription",
                table: "Races");

            migrationBuilder.DropColumn(
                name: "WhereDescription",
                table: "Races");

            migrationBuilder.DropColumn(
                name: "WhoDescription",
                table: "Races");
        }
    }
}
