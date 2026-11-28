using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Cadenza.Infrastructure.Persistence.Migrations
{
    // Replaces track-owned file associations with disc-owned physical inventory that can be rescanned.
    /// <inheritdoc />
    public partial class ReplaceTrackLocationsWithDiscAudioFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TrackFileLocations");

            // The rejected pre-release model created reproducible scan observations
            // with false catalog-track associations. Reset only that provisional
            // filesystem index; catalog rows and configured roots remain intact.
            migrationBuilder.Sql("DELETE FROM [DiscFileLocations];");

            migrationBuilder.CreateTable(
                name: "AudioFileLocations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DiscFileLocationId = table.Column<long>(type: "bigint", nullable: false),
                    PhysicalTrackIndex = table.Column<int>(type: "int", nullable: true),
                    RelativeFilePath = table.Column<string>(type: "nvarchar(max)", nullable: false, collation: "Latin1_General_100_CI_AS"),
                    RelativeFilePathKey = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    LastSeenUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastVerifiedUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AudioFileLocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AudioFileLocations_DiscFileLocations_DiscFileLocationId",
                        column: x => x.DiscFileLocationId,
                        principalTable: "DiscFileLocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AudioFileLocations_DiscFileLocationId_RelativeFilePathKey",
                table: "AudioFileLocations",
                columns: new[] { "DiscFileLocationId", "RelativeFilePathKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AudioFileLocations");

            migrationBuilder.CreateTable(
                name: "TrackFileLocations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DiscFileLocationId = table.Column<long>(type: "bigint", nullable: false),
                    TrackId = table.Column<int>(type: "int", nullable: true),
                    IsPreferred = table.Column<bool>(type: "bit", nullable: false),
                    LastSeenUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastVerifiedUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ObservedTrackIndex = table.Column<int>(type: "int", nullable: false),
                    RelativeFilePath = table.Column<string>(type: "nvarchar(max)", nullable: false, collation: "Latin1_General_100_CI_AS"),
                    RelativeFilePathKey = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: false, collation: "Latin1_General_100_CI_AS"),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrackFileLocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TrackFileLocations_DiscFileLocations_DiscFileLocationId",
                        column: x => x.DiscFileLocationId,
                        principalTable: "DiscFileLocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TrackFileLocations_Tracks_TrackId",
                        column: x => x.TrackId,
                        principalTable: "Tracks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TrackFileLocations_DiscFileLocationId_RelativeFilePathKey",
                table: "TrackFileLocations",
                columns: new[] { "DiscFileLocationId", "RelativeFilePathKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrackFileLocations_TrackId",
                table: "TrackFileLocations",
                column: "TrackId");

            migrationBuilder.CreateIndex(
                name: "IX_TrackFileLocations_TrackId_IsPreferred",
                table: "TrackFileLocations",
                columns: new[] { "TrackId", "IsPreferred" },
                unique: true,
                filter: "[TrackId] IS NOT NULL AND [IsPreferred] = 1");
        }
    }
}
