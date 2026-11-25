using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations
{
    // Adds disc media and audio-format fields and infers known historical file media.
    /// <inheritdoc />
    public partial class AddDiscMediaMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FileBitDepth",
                table: "Discs",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddColumn<string>(
                name: "FileBitRate",
                table: "Discs",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddColumn<string>(
                name: "FileCodec",
                table: "Discs",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddColumn<string>(
                name: "FileFormat",
                table: "Discs",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Unknown",
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddColumn<string>(
                name: "FileSampleRate",
                table: "Discs",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.AddColumn<string>(
                name: "Media",
                table: "Discs",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "CD",
                collation: "Latin1_General_100_CI_AS");

            migrationBuilder.Sql(
                """
                UPDATE [d]
                SET [Media] = N'File',
                    [FileFormat] = N'Lossless'
                FROM [Discs] AS [d]
                WHERE [d].[NotesMarkdown] LIKE N'%download%'
                   OR [d].[NotesMarkdown] LIKE N'%FLAC%'
                   OR EXISTS
                   (
                       SELECT 1
                       FROM [Tracks] AS [t]
                       WHERE [t].[DiscId] = [d].[Id]
                         AND ([t].[NotesMarkdown] LIKE N'%download%'
                              OR [t].[NotesMarkdown] LIKE N'%FLAC%')
                   );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FileBitDepth",
                table: "Discs");

            migrationBuilder.DropColumn(
                name: "FileBitRate",
                table: "Discs");

            migrationBuilder.DropColumn(
                name: "FileCodec",
                table: "Discs");

            migrationBuilder.DropColumn(
                name: "FileFormat",
                table: "Discs");

            migrationBuilder.DropColumn(
                name: "FileSampleRate",
                table: "Discs");

            migrationBuilder.DropColumn(
                name: "Media",
                table: "Discs");
        }
    }
}
