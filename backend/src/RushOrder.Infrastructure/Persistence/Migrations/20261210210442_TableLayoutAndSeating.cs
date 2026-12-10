using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RushOrder.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TableLayoutAndSeating : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing tables keep their position and become the default 96 px square.
            migrationBuilder.AddColumn<int>(
                name: "GuestCount",
                table: "tables",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Height",
                table: "tables",
                type: "double precision",
                nullable: false,
                defaultValue: 96.0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "OccupiedSince",
                table: "tables",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Shape",
                table: "tables",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Square");

            migrationBuilder.AddColumn<Guid>(
                name: "WaiterId",
                table: "tables",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Width",
                table: "tables",
                type: "double precision",
                nullable: false,
                defaultValue: 96.0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GuestCount",
                table: "tables");

            migrationBuilder.DropColumn(
                name: "Height",
                table: "tables");

            migrationBuilder.DropColumn(
                name: "OccupiedSince",
                table: "tables");

            migrationBuilder.DropColumn(
                name: "Shape",
                table: "tables");

            migrationBuilder.DropColumn(
                name: "WaiterId",
                table: "tables");

            migrationBuilder.DropColumn(
                name: "Width",
                table: "tables");
        }
    }
}
