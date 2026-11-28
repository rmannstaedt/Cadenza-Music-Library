using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations
{
    // Moves early editable metadata into normalized genre, label, and note fields for the catalog editor.
    /// <inheritdoc />
    public partial class AddInteractiveEditingFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Artist",
                table: "Tracks",
                type: "nvarchar(512)",
                maxLength: 512,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(256)",
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Genre",
                table: "Tracks",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "Unknown");

            migrationBuilder.Sql(
                """
                UPDATE Tracks
                SET Genre = CASE LOWER(Discs.Genre)
                    WHEN 'baroque' THEN 'Baroque'
                    WHEN 'classic' THEN 'Classic'
                    WHEN 'romantic' THEN 'Romantic'
                    WHEN 'modern' THEN 'Modern'
                    WHEN 'contemporary' THEN 'Contemporary'
                    WHEN 'opera' THEN 'Opera'
                    WHEN 'vocal' THEN 'Vocal'
                    WHEN 'chamber' THEN 'Chamber'
                    WHEN '' THEN 'Unknown'
                    ELSE 'Other'
                END
                FROM Tracks
                INNER JOIN Discs ON Discs.Id = Tracks.DiscId
                """);

            migrationBuilder.DropColumn(
                name: "Genre",
                table: "Discs");

            migrationBuilder.AddColumn<string>(
                name: "NotesMarkdown",
                table: "Tracks",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Label",
                table: "Discs",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "NotesMarkdown",
                table: "Discs",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Quality",
                table: "Discs",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Unknown");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Genre",
                table: "Tracks");

            migrationBuilder.DropColumn(
                name: "NotesMarkdown",
                table: "Tracks");

            migrationBuilder.DropColumn(
                name: "Label",
                table: "Discs");

            migrationBuilder.DropColumn(
                name: "NotesMarkdown",
                table: "Discs");

            migrationBuilder.DropColumn(
                name: "Quality",
                table: "Discs");

            migrationBuilder.AlterColumn<string>(
                name: "Artist",
                table: "Tracks",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(512)",
                oldMaxLength: 512,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Genre",
                table: "Discs",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql(
                """
                UPDATE Discs
                SET Genre = COALESCE(FirstTrack.Genre, '')
                FROM Discs
                OUTER APPLY (
                    SELECT TOP 1 Tracks.Genre
                    FROM Tracks
                    WHERE Tracks.DiscId = Discs.Id
                    ORDER BY Tracks.Id
                ) AS FirstTrack
                """);
        }
    }
}
