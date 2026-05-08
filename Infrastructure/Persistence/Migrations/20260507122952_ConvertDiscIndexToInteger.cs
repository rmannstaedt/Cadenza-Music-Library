using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MusicLibrary.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConvertDiscIndexToInteger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Discs_LegacyKey",
                table: "Discs");

            migrationBuilder.RenameColumn(
                name: "LegacyKey",
                table: "Discs",
                newName: "DiscIndex");

            migrationBuilder.AlterColumn<int>(
                name: "DiscIndex",
                table: "Discs",
                type: "int",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(64)",
                oldMaxLength: 64);

            migrationBuilder.CreateIndex(
                name: "IX_Discs_DiscIndex",
                table: "Discs",
                column: "DiscIndex",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Discs_DiscIndex",
                table: "Discs");

            migrationBuilder.AlterColumn<string>(
                name: "DiscIndex",
                table: "Discs",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.RenameColumn(
                name: "DiscIndex",
                table: "Discs",
                newName: "LegacyKey");

            migrationBuilder.CreateIndex(
                name: "IX_Discs_LegacyKey",
                table: "Discs",
                column: "LegacyKey",
                unique: true);
        }
    }
}
