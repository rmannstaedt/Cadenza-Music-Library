using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations
{
    // Backfills stable per-disc track numbers and enforces their uniqueness.
    /// <inheritdoc />
    public partial class AddTrackIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tracks_DiscId",
                table: "Tracks");

            migrationBuilder.AddColumn<int>(
                name: "TrackIndex",
                table: "Tracks",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql(
                """
                WITH NumberedTracks AS
                (
                    SELECT
                        [Id],
                        ROW_NUMBER() OVER (PARTITION BY [DiscId] ORDER BY [Id]) AS [TrackIndex]
                    FROM [Tracks]
                )
                UPDATE [Tracks]
                SET [TrackIndex] = [NumberedTracks].[TrackIndex]
                FROM [Tracks]
                INNER JOIN [NumberedTracks] ON [Tracks].[Id] = [NumberedTracks].[Id];
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Tracks_DiscId_TrackIndex",
                table: "Tracks",
                columns: new[] { "DiscId", "TrackIndex" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tracks_DiscId_TrackIndex",
                table: "Tracks");

            migrationBuilder.DropColumn(
                name: "TrackIndex",
                table: "Tracks");

            migrationBuilder.CreateIndex(
                name: "IX_Tracks_DiscId",
                table: "Tracks",
                column: "DiscId");
        }
    }
}
