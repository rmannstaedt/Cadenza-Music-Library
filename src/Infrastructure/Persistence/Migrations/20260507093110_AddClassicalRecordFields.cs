using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations
{
    // Adds classical credits and the original track-level filing field used by early imports.
    /// <inheritdoc />
    public partial class AddClassicalRecordFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FiledUnder",
                table: "Tracks",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PerformedBy",
                table: "Tracks",
                type: "nvarchar(1024)",
                maxLength: 1024,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FiledUnder",
                table: "Tracks");

            migrationBuilder.DropColumn(
                name: "PerformedBy",
                table: "Tracks");
        }
    }
}
