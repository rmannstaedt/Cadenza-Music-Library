using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations
{
    // Carries artist values into performer credits before dropping the superseded field.
    /// <inheritdoc />
    public partial class RemoveArtistField : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE Tracks
                SET PerformedBy = Artist
                WHERE (PerformedBy IS NULL OR LTRIM(RTRIM(PerformedBy)) = '')
                    AND Artist IS NOT NULL
                    AND LTRIM(RTRIM(Artist)) <> ''
                """);

            migrationBuilder.DropColumn(
                name: "Artist",
                table: "Tracks");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Artist",
                table: "Tracks",
                type: "nvarchar(512)",
                maxLength: 512,
                nullable: true,
                collation: "Latin1_General_100_CI_AS");
        }
    }
}
