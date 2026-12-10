using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChamberQ.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ChamberLocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "area",
                table: "chambers",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "latitude",
                table: "chambers",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "longitude",
                table: "chambers",
                type: "double precision",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_chambers_area",
                table: "chambers",
                column: "area");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_chambers_area",
                table: "chambers");

            migrationBuilder.DropColumn(
                name: "area",
                table: "chambers");

            migrationBuilder.DropColumn(
                name: "latitude",
                table: "chambers");

            migrationBuilder.DropColumn(
                name: "longitude",
                table: "chambers");
        }
    }
}
